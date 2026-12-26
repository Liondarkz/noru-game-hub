using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Noru.App.Services;
using Noru.App.ViewModels;
using Noru.Core.Abstractions;
using Noru.Core.Scanning;
using Noru.Database;
using Noru.GameScanner.Common;
using Noru.GameScanner.Engine;
using Noru.GameScanner.Library;
using Noru.GameScanner.Providers;
using Noru.Infrastructure.Logging;
using Noru.Launcher;
using Noru.Launcher.Platform;
using Noru.Launcher.Sessions;
using Noru.Metadata.Cache;
using Noru.Metadata.Engine;
using Noru.Metadata.Sources;
using System.Net.Http;
using Noru.Infrastructure.Paths;
using Noru.Infrastructure.Runtime;
using Noru.Infrastructure.Security;
using Noru.Settings;
using Serilog;

namespace Noru.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "Disposed in OnExit; Application has no Dispose hook.")]
public partial class App : Application
{
    private const string AppId = "NORU-GAME-HUB";
    private SingleInstanceGuard? _instanceGuard;
    private IHost? _host;

    /// <summary>NORU is really ending (Sair, update, Windows shutting down): closing the window must not hide it in the tray.</summary>
    public static bool Quitting { get; private set; }

    public static void Quit(int exitCode = 0)
    {
        Quitting = true;
        Current.Shutdown(exitCode);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Quitting = true;
        base.OnSessionEnding(e);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A test run with its own data folder is a separate NORU: it neither blocks nor talks to the one in use.
        var testRoot = Environment.GetEnvironmentVariable("NORU_DATA_ROOT");
        _instanceGuard = new SingleInstanceGuard(string.IsNullOrWhiteSpace(testRoot) ? AppId
            : $"{AppId}-{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(testRoot.ToUpperInvariant())))[..12]}");
        if (!_instanceGuard.IsPrimary)
        {
            // Forward arguments (e.g. "--launch {id} --tv" from Sunshine) to the running instance and exit.
            await _instanceGuard.SendToPrimaryAsync(e.Args, TimeSpan.FromSeconds(3));
            Shutdown(0);
            return;
        }

        var paths = new AppPaths();
        paths.EnsureCreated();
        Log.Logger = LoggingSetup.CreateLogger(paths.LogsDirectory);
        Log.Information("NORU GAME HUB starting. Version {Version}, portable {Portable}, data {DataRoot}",
            typeof(App).Assembly.GetName().Version, paths.IsPortable, paths.DataRoot);

        RegisterGlobalExceptionHandlers();

        try
        {
#pragma warning disable WPF0001 // Fluent theme is marked experimental in WPF; used for dark base control styles
            ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001

            _host = BuildHost(paths);
            await _host.StartAsync();

            var initResult = await _host.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var startupInfo = _host.Services.GetRequiredService<StartupInfo>();
            startupInfo.Database = initResult;

            var themeService = _host.Services.GetRequiredService<ThemeService>();
            await themeService.ApplySavedAsync();
            var diagnostics = await _host.Services.GetRequiredService<ISettingsService>()
                .GetAsync<DiagnosticsSettings>(SettingKeys.Diagnostics);
            LogLevelApplier.Apply(diagnostics.MinimumLogLevel);

            _instanceGuard.ArgumentsReceived += OnSecondaryInstanceArguments;
            _instanceGuard.StartListening();

            var window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            await window.InitializeAsync();
            // Only on a normal start: a game launch or Big Picture must not wait for (or be covered by) the opening.
            var bigPicture = await _host.Services.GetRequiredService<ISettingsService>().GetAsync<BigPictureSettings>(SettingKeys.BigPicture);
            var openBigPicture = BigPictureArgs.Requested(e.Args) || bigPicture.OpenOnStartup;
            var appearance = await _host.Services.GetRequiredService<ISettingsService>().GetAsync<AppearanceSettings>(SettingKeys.Appearance);
            var intro = appearance.ShowIntro && Motion.Enabled && !openBigPicture && !LaunchCommand.TryParse(e.Args, out _, out _);
            if (intro) window.PrepareIntro();
            window.Show();
            if (intro) window.PlayIntro();
            Log.Information("Main window shown");
            await _host.Services.GetRequiredService<QuickMenuService>().ApplyAsync();
            _host.Services.GetRequiredService<PadShellService>().Attach(window);

            // Startup/periodic scans run in the background and never block the UI.
            await _host.Services.GetRequiredService<GameSessionTracker>().RecoverInterruptedSessionsAsync();
            await _host.Services.GetRequiredService<DownloadsMonitor>().StartAsync();
            if (!await HandleLaunchCommandAsync(e.Args) && openBigPicture)
                await _host.Services.GetRequiredService<BigPictureLauncher>().OpenAsync();
            await _host.Services.GetRequiredService<LibraryScanService>().StartAutomaticScansAsync();
            _ = _host.Services.GetRequiredService<UpdateMonitor>().RunAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Fatal error during startup");
            MessageBox.Show(
                $"O NORU não conseguiu iniciar.\n\n{ex.Message}\n\nDetalhes foram gravados em:\n{paths.LogsDirectory}",
                "NORU GAME HUB", MessageBoxButton.OK, MessageBoxImage.Error);
            Quit(1);
        }
    }

    private static IHost BuildHost(AppPaths paths) =>
        Host.CreateDefaultBuilder()
            .UseSerilog(dispose: false)
            .ConfigureServices(services =>
            {
                services.AddSingleton<IAppPaths>(paths);
                services.AddSingleton<IClock, SystemClock>();
                services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
                services.AddDbContextFactory<NoruDbContext>(o =>
                    o.UseSqlite(DatabaseInitializer.BuildConnectionString(paths.DatabasePath)));
                services.AddSingleton<DatabaseInitializer>();
                services.AddSingleton<ISettingsService, SettingsService>();
                services.AddSingleton<ISecretStore, SecretStore>();
                services.AddSingleton<StartupInfo>();
                services.AddSingleton<ThemeService>();
                services.AddSingleton<TrayService>();
                // Phase 2 — library scanner (read-only providers) and management
                services.AddSingleton<IRegistryReader, WindowsRegistryReader>();
                services.AddSingleton(sp => new ScanEnvironment { Registry = sp.GetRequiredService<IRegistryReader>() });
                services.AddSingleton<IPackagedAppSource, WindowsPackagedAppSource>();
                services.AddSingleton<IGameLibraryProvider, SteamProvider>();
                services.AddSingleton<IGameLibraryProvider, EpicProvider>();
                services.AddSingleton<IGameLibraryProvider, GogProvider>();
                services.AddSingleton<IGameLibraryProvider, UbisoftProvider>();
                services.AddSingleton<IGameLibraryProvider, EaProvider>();
                services.AddSingleton<IGameLibraryProvider, BattleNetProvider>();
                services.AddSingleton<IGameLibraryProvider, XboxProvider>();
                services.AddSingleton<IGameLibraryProvider, RiotProvider>();
                services.AddSingleton<IGameLibraryProvider, RockstarProvider>();
                services.AddSingleton<IGameLibraryProvider, ManualFolderProvider>();
                services.AddSingleton<ScanEngine>();
                services.AddSingleton<LibraryManager>();
                services.AddSingleton<Noru.GameScanner.Providers.SteamInstallWatcher>();
                services.AddSingleton<LibraryScanService>();
                services.AddSingleton<GameSuggester>();
                services.AddSingleton<SuggestionService>();
                services.AddSingleton<IDialogService, DialogService>();
                // Phase 3: covers and metadata
                services.AddSingleton(_ => NoruHttp.CreateClient());
                services.AddSingleton<ISteamLocator, RegistrySteamLocator>();
                services.AddSingleton<SteamLocalArt>();
                services.AddSingleton(sp => new SteamStoreClient(sp.GetRequiredService<HttpClient>(), new RequestGate(TimeSpan.FromSeconds(1.5))));
                services.AddSingleton(sp => new SteamGridDbClient(sp.GetRequiredService<HttpClient>(), new RequestGate(TimeSpan.FromSeconds(0.5))));
                services.AddSingleton<ImageCache>();
                services.AddSingleton<MetadataService>();
                services.AddSingleton<DownloadManager>();
                services.AddSingleton<DownloadsMonitor>();
                services.AddTransient<DownloadsViewModel>();
                // Phase 4: launcher and play sessions
                services.AddSingleton<IProcessLauncher, WindowsProcessLauncher>();
                services.AddSingleton<IProcessInspector, WindowsProcessInspector>();
                services.AddSingleton<ISteamRunningSignal, RegistrySteamRunningSignal>();
                services.AddSingleton<ISteamLaunchProgress, SteamLaunchLog>();
                services.AddSingleton(sp => new GameSessionTracker(
                    sp.GetRequiredService<IDbContextFactory<NoruDbContext>>(), sp.GetRequiredService<IProcessLauncher>(),
                    sp.GetRequiredService<IProcessInspector>(), sp.GetRequiredService<ISteamRunningSignal>(),
                    sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<IClock>(),
                    sp.GetRequiredService<ILogger<GameSessionTracker>>(), steamProgress: sp.GetRequiredService<ISteamLaunchProgress>()));
                services.AddSingleton<LaunchOptionsService>();
                services.AddSingleton<PlayService>();
                // Phase 5: emulators and ROMs
                services.AddSingleton<Noru.Emulators.Detection.IEmulatorSearchLocations, Noru.Emulators.Detection.WindowsEmulatorSearchLocations>();
                services.AddSingleton<Noru.Emulators.Detection.EmulatorDetector>();
                services.AddSingleton<Noru.Emulators.EmulatorService>();
                services.AddTransient<EmulatorsViewModel>();

                // Phase 6: NORU TV (Sunshine + Moonlight)
                services.AddSingleton(new Noru.Streaming.StreamingHostOptions(Environment.ProcessPath ?? System.IO.Path.Combine(AppContext.BaseDirectory, "NoruGameHub.exe")));
                services.AddSingleton<Noru.Streaming.Sunshine.ISunshineHost, Noru.Streaming.Sunshine.WindowsSunshineHost>();
                services.AddSingleton<Noru.Streaming.Sunshine.ISunshineConnectionFactory, Noru.Streaming.Sunshine.SunshineConnectionFactory>();
                services.AddSingleton<Noru.Streaming.Network.INetworkProbe, Noru.Streaming.Network.WindowsNetworkProbe>();
                services.AddSingleton<Noru.Streaming.StreamingService>();
                services.AddTransient<TvViewModel>();
                // Phase 7: Big Picture (controller / TV interface)
                services.AddSingleton<Noru.BigPicture.Input.IGamepadReader, Noru.BigPicture.Input.XInputReader>();
                services.AddSingleton<Noru.BigPicture.Input.IMouseOutput, Noru.BigPicture.Input.WindowsMouseOutput>();
                services.AddSingleton<Noru.BigPicture.Input.PadMouse>();
                services.AddSingleton<Noru.BigPicture.Input.GamepadService>();
                services.AddSingleton<Noru.BigPicture.QuickMenu.IWindowControl, Noru.BigPicture.QuickMenu.WindowControl>();
                services.AddSingleton<QuickMenuService>();
                services.AddSingleton<PadShellService>();
                services.AddSingleton<Noru.BigPicture.IBigPictureHost, BigPictureHost>();
                services.AddSingleton<BigPictureLauncher>();
                // Updates: public GitHub releases, installed only on the user's click
                services.AddSingleton(sp => new Noru.Updates.UpdateService(sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<ISettingsService>(),
                    paths, sp.GetRequiredService<IClock>(), new Noru.Updates.UpdateSource(BuildValue("NoruUpdateFeed"), BuildValue("NoruUpdateDownloads")),
                    RunningVersion(), sp.GetRequiredService<ILogger<Noru.Updates.UpdateService>>()));
                services.AddSingleton<UpdateMonitor>();
                services.AddTransient<UpdateViewModel>();
                services.AddSingleton<ShellViewModel>();
                services.AddSingleton<INavigationService>(sp => sp.GetRequiredService<ShellViewModel>());
                services.AddTransient<GameDetailViewModel>();
                services.AddTransient<ScanHistoryViewModel>();
                services.AddTransient<HomeViewModel>();
                services.AddTransient<LibraryViewModel>();
                services.AddTransient<AddGameViewModel>();
                services.AddTransient<SettingsViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

    private static string BuildValue(string key) => typeof(App).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == key).Value!;

    /// <summary>Three numbers, like the release tags (0.9.0, not 0.9.0.0).</summary>
    private static Version RunningVersion()
    {
        var v = typeof(App).Assembly.GetName().Version!;
        return new Version(v.Major, v.Minor, v.Build);
    }

    private void OnSecondaryInstanceArguments(object? sender, IReadOnlyList<string> args)
    {
        Log.Information("Arguments received from a secondary instance: {Args}", args);
        Dispatcher.BeginInvoke(async () =>
        {
            if (await HandleLaunchCommandAsync(args)) return;
            if (BigPictureArgs.Requested(args) && _host is not null)
            {
                await _host.Services.GetRequiredService<BigPictureLauncher>().OpenAsync();
                return;
            }
            (MainWindow as MainWindow)?.Restore();
        });
    }

    /// <summary>"--launch {gameId} [--tv]": starts the game (or reports that it is already running) and shows its page.</summary>
    private async Task<bool> HandleLaunchCommandAsync(IReadOnlyList<string> args)
    {
        if (_host is null || !LaunchCommand.TryParse(args, out var gameId, out var tv)) return false;
        try
        {
            var result = await _host.Services.GetRequiredService<GameSessionTracker>().LaunchAsync(gameId, tv ? Noru.Core.Domain.PlayMode.Tv : Noru.Core.Domain.PlayMode.Local);
            Log.Information("Command-line launch of {GameId}: {Outcome} ({Message})", gameId, result.Outcome, result.Message);
            if (result.Outcome == LaunchOutcome.AlreadyRunning) _host.Services.GetRequiredService<GameSessionTracker>().BringToFront(gameId);
            if (result.Outcome == LaunchOutcome.Failed)
            {
                _host.Services.GetRequiredService<INavigationService>().ShowGame(gameId);
                (MainWindow as MainWindow)?.Restore(); // it may be in the tray
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            Log.Error(ex, "Command-line launch failed for {GameId}", gameId);
        }
        return true;
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Unobserved task exception");
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception (terminating: {Terminating})", args.IsTerminating);
    }

    private bool _showingErrorDialog;

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI exception");
        e.Handled = true; // keep the app alive when possible
        // MessageBox pumps messages: a repeating layout/render error would re-enter here and overflow the stack.
        if (_showingErrorDialog) return;
        _showingErrorDialog = true;
        try
        {
            MessageBox.Show($"Ocorreu um erro inesperado e ele foi registrado no log.\n\n{e.Exception.Message}",
                "NORU GAME HUB", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _showingErrorDialog = false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host is { } host)
            {
                host.Services.GetRequiredService<TrayService>().Remove();
                // Synchronous, bounded shutdown off the UI thread: the dispatcher is already shutting down here, so an
                // awaited continuation would never resume (async services such as the download queue must be disposed).
                var stopped = Task.Run(async () =>
                {
                    // Record play time so far; running games are left alone.
                    await host.Services.GetRequiredService<GameSessionTracker>().StopAllAsync();
                    await host.StopAsync(TimeSpan.FromSeconds(3));
                    if (host is IAsyncDisposable asyncHost) await asyncHost.DisposeAsync();
                    else host.Dispose();
                }).Wait(TimeSpan.FromSeconds(6));
                if (!stopped) Log.Warning("Host shutdown timed out; exiting anyway");
            }
            Log.Information("NORU GAME HUB exited with code {ExitCode}", e.ApplicationExitCode);
        }
        catch (AggregateException ex)
        {
            Log.Error(ex, "Error during shutdown");
        }
        finally
        {
            _instanceGuard?.Dispose();
            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }
}
