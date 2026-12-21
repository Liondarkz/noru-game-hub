using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Noru.Core.Domain;

namespace Noru.Database;

public class NoruDbContext(DbContextOptions<NoruDbContext> options) : DbContext(options)
{
    public DbSet<Platform> Platforms => Set<Platform>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameInstallation> GameInstallations => Set<GameInstallation>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<GameGenre> GameGenres => Set<GameGenre>();
    public DbSet<GameImage> GameImages => Set<GameImage>();
    public DbSet<PlaySession> PlaySessions => Set<PlaySession>();
    public DbSet<LibraryFolder> LibraryFolders => Set<LibraryFolder>();
    public DbSet<ScanRun> ScanRuns => Set<ScanRun>();
    public DbSet<ScanRunItem> ScanRunItems => Set<ScanRunItem>();
    public DbSet<IgnoredInstallation> IgnoredInstallations => Set<IgnoredInstallation>();
    public DbSet<GameConsole> Consoles => Set<GameConsole>();
    public DbSet<Emulator> Emulators => Set<Emulator>();
    public DbSet<EmulatorConsoleConfig> EmulatorConsoleConfigs => Set<EmulatorConsoleConfig>();
    public DbSet<Rom> Roms => Set<Rom>();
    public DbSet<ControllerMapping> ControllerMappings => Set<ControllerMapping>();
    public DbSet<StreamingDevice> StreamingDevices => Set<StreamingDevice>();
    public DbSet<StreamingProfile> StreamingProfiles => Set<StreamingProfile>();
    public DbSet<SunshineAppLink> SunshineAppLinks => Set<SunshineAppLink>();
    public DbSet<SettingEntry> Settings => Set<SettingEntry>();
    public DbSet<SecretEntry> Secrets => Set<SecretEntry>();
    public DbSet<DiagnosticEvent> DiagnosticEvents => Set<DiagnosticEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        // SQLite cannot order/compare DateTimeOffset natively: store as UTC ticks (sortable INTEGER).
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NoruDbContext).Assembly);
    }

    private sealed class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
        v => v.UtcTicks,
        v => new DateTimeOffset(v, TimeSpan.Zero));
}
