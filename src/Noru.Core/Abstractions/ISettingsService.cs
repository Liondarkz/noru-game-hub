namespace Noru.Core.Abstractions;

public interface ISettingsService
{
    Task<T> GetAsync<T>(string key, CancellationToken ct = default) where T : class, new();
    Task SetAsync<T>(string key, T value, CancellationToken ct = default) where T : class;
}

public interface ISecretStore
{
    Task<string?> GetAsync(string key, CancellationToken ct = default);
    Task SetAsync(string key, string value, CancellationToken ct = default);
    Task<bool> RemoveAsync(string key, CancellationToken ct = default);
    Task<bool> HasAsync(string key, CancellationToken ct = default);
}
