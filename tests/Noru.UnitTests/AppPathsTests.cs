using Noru.Infrastructure.Paths;
using Shouldly;

namespace Noru.UnitTests;

public sealed class AppPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "noru-tests", Guid.NewGuid().ToString("N"));

    public AppPathsTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Installed_mode_uses_local_app_data_noru()
    {
        var localAppData = Path.Combine(_root, "LocalAppData");
        var paths = new AppPaths(baseDirectory: _root, localAppData: localAppData);

        paths.IsPortable.ShouldBeFalse();
        paths.DataRoot.ShouldBe(Path.Combine(localAppData, "NORU"));
        paths.DatabasePath.ShouldBe(Path.Combine(localAppData, "NORU", "noru.db"));
    }

    [Fact]
    public void Portable_flag_moves_data_next_to_executable()
    {
        File.WriteAllText(Path.Combine(_root, AppPaths.PortableFlagFileName), string.Empty);
        var paths = new AppPaths(baseDirectory: _root, localAppData: Path.Combine(_root, "unused"));

        paths.IsPortable.ShouldBeTrue();
        paths.DataRoot.ShouldBe(Path.Combine(_root, "Data"));
        paths.LogsDirectory.ShouldStartWith(paths.DataRoot);
        paths.ImageCacheDirectory.ShouldStartWith(paths.DataRoot);
        paths.BackupsDirectory.ShouldStartWith(paths.DataRoot);
    }

    [Fact]
    public void EnsureCreated_creates_all_directories()
    {
        var paths = new AppPaths(baseDirectory: _root, localAppData: Path.Combine(_root, "lad"));
        paths.EnsureCreated();

        Directory.Exists(paths.LogsDirectory).ShouldBeTrue();
        Directory.Exists(paths.ImageCacheDirectory).ShouldBeTrue();
        Directory.Exists(paths.BackupsDirectory).ShouldBeTrue();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
