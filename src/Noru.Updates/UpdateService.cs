using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Settings;

namespace Noru.Updates;

public enum UpdateCheckOutcome { Skipped, UpToDate, Available, Failed }

public sealed record UpdateCheck(UpdateCheckOutcome Outcome, AvailableUpdate? Update = null);

/// <summary>The download did not match the published checksum, or could not be verified. It was discarded.</summary>
public sealed class UpdateVerificationException(string message) : Exception(message);

/// <summary>
/// Asks GitHub for the latest NORU release (at most once a day, only the public release description; nothing about the
/// user or the library is sent) and downloads its installer. Never installs: that is the user's click, handled by the app.
/// </summary>
public sealed class UpdateService(HttpClient http, ISettingsService settings, IAppPaths paths, IClock clock, UpdateSource source,
    Version current, ILogger<UpdateService> logger)
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    private const long MaxInstallerBytes = 400L * 1024 * 1024;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    private string Folder => Path.Combine(paths.DataRoot, "updates");

    /// <param name="force">The user asked: ignores the setting and the daily limit.</param>
    public async Task<UpdateCheck> CheckAsync(bool force = false, CancellationToken ct = default)
    {
        var cfg = await settings.GetAsync<UpdateSettings>(SettingKeys.Updates, ct);
        if (!force)
        {
            if (!cfg.Notify) return new(UpdateCheckOutcome.Skipped);
            // A version already known to be newer is asked for again on every start, so its notice does not vanish for a day.
            var known = ReleaseFeed.ParseVersion(cfg.LatestVersion);
            var elapsed = clock.UtcNow - (cfg.LastCheck ?? DateTimeOffset.MinValue);
            if ((known is null || known <= current) && elapsed >= TimeSpan.Zero && elapsed < Interval) return new(UpdateCheckOutcome.Skipped);
        }

        string json;
        try
        {
            json = await http.GetStringAsync(new Uri(source.LatestReleaseUrl), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogInformation("Update check failed: {Reason}", ex.Message); // offline is normal; try again later
            return new(UpdateCheckOutcome.Failed);
        }

        var latest = ReleaseFeed.Parse(json, source);
        if (latest is null)
        {
            logger.LogWarning("Update check: the release description was not understood");
            return new(UpdateCheckOutcome.Failed);
        }
        cfg = await settings.GetAsync<UpdateSettings>(SettingKeys.Updates, ct); // Settings may have been saved meanwhile
        cfg.LastCheck = clock.UtcNow;
        cfg.LatestVersion = latest.VersionText;
        await settings.SetAsync(SettingKeys.Updates, cfg, ct);
        logger.LogInformation("Update check: latest {Latest}, running {Current}", latest.VersionText, current.ToString(3));
        return latest.Version > current ? new(UpdateCheckOutcome.Available, latest) : new(UpdateCheckOutcome.UpToDate);
    }

    /// <summary>Downloads the installer into NORU's data folder and returns its path once the SHA-256 matches the published one.</summary>
    public async Task<string> DownloadInstallerAsync(AvailableUpdate update, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.InstallerUrl is null || update.InstallerName is null || update.ChecksumsUrl is null)
            throw new UpdateVerificationException("Esta versão não tem um instalador que o NORU possa conferir.");

        var expected = ReleaseFeed.ChecksumOf(await http.GetStringAsync(new Uri(update.ChecksumsUrl), ct), update.InstallerName)
            ?? throw new UpdateVerificationException("A lista de verificação desta versão não inclui o instalador.");

        Directory.CreateDirectory(Folder);
        CleanUp(update.InstallerName);
        var target = Path.Combine(Folder, update.InstallerName);
        if (File.Exists(target) && await MatchesAsync(target, expected, ct)) return target;

        var partial = target + ".part";
        try
        {
            using var response = await http.GetAsync(new Uri(update.InstallerUrl), HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            if (total > MaxInstallerBytes) throw new UpdateVerificationException("O arquivo é maior do que o esperado.");
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var buffer = new byte[81920];
                long done = 0;
                while (true)
                {
                    stall.CancelAfter(StallTimeout);
                    int read;
                    try { read = await input.ReadAsync(buffer, stall.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HttpRequestException("The download stalled."); }
                    if (read == 0) break;
                    done += read;
                    if (done > MaxInstallerBytes) throw new UpdateVerificationException("O arquivo é maior do que o esperado.");
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    if (total > 0) progress?.Report((double)done / total.Value);
                }
            }
            if (!await MatchesAsync(partial, expected, ct))
            {
                logger.LogError("Update {Version}: checksum mismatch, download discarded", update.VersionText);
                throw new UpdateVerificationException("O arquivo baixado não confere com o publicado e foi descartado.");
            }
            File.Move(partial, target, overwrite: true);
            logger.LogInformation("Update {Version} downloaded and verified", update.VersionText);
            return target;
        }
        finally
        {
            TryDelete(partial);
        }
    }

    /// <summary>Removes installers of earlier updates (only files this service creates).</summary>
    public void CleanUp(string? keep = null)
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var file in Directory.EnumerateFiles(Folder, "NORU-GAME-HUB-*-instalador.exe*"))
            if (Path.GetFileName(file) != keep) TryDelete(file);
    }

    private static async Task<bool> MatchesAsync(string path, string expected, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* still in use: the next update removes it */ }
    }
}
