using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Noru.Core.Domain;
using Noru.Database.Seed;

namespace Noru.Database.Configurations;

internal sealed class PlatformConfig : IEntityTypeConfiguration<Platform>
{
    public void Configure(EntityTypeBuilder<Platform> b)
    {
        b.Property(x => x.Key).HasMaxLength(32);
        b.Property(x => x.Name).HasMaxLength(64);
        b.HasIndex(x => x.Key).IsUnique();
        b.HasData(SeedData.Platforms);
    }
}

internal sealed class GameConfig : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> b)
    {
        b.Property(x => x.Title).HasMaxLength(512);
        b.Property(x => x.SortTitle).HasMaxLength(512);
        b.HasIndex(x => x.SortTitle);
        b.HasIndex(x => x.NormalizedTitle);
        b.HasIndex(x => x.NeedsConfirmation);
        b.HasIndex(x => x.LastPlayedAt);
        b.HasIndex(x => x.AddedAt);
        b.HasIndex(x => x.IsFavorite);
        b.HasIndex(x => x.IsHidden);
        b.HasIndex(x => x.MetadataFetchedAt);
        b.Property(x => x.MetadataStatus).HasMaxLength(256);
        b.HasOne(x => x.Console).WithMany().HasForeignKey(x => x.ConsoleId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class GameInstallationConfig : IEntityTypeConfiguration<GameInstallation>
{
    public void Configure(EntityTypeBuilder<GameInstallation> b)
    {
        b.Property(x => x.ExternalId).HasMaxLength(512);
        b.HasIndex(x => new { x.PlatformId, x.ExternalId }).IsUnique();
        b.HasOne(x => x.Game).WithMany(g => g.Installations).HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Platform).WithMany().HasForeignKey(x => x.PlatformId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GenreConfig : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> b)
    {
        b.Property(x => x.Name).HasMaxLength(128);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class GameGenreConfig : IEntityTypeConfiguration<GameGenre>
{
    public void Configure(EntityTypeBuilder<GameGenre> b)
    {
        b.HasKey(x => new { x.GameId, x.GenreId });
        b.HasOne(x => x.Game).WithMany(g => g.Genres).HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Genre).WithMany(g => g.Games).HasForeignKey(x => x.GenreId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GameImageConfig : IEntityTypeConfiguration<GameImage>
{
    public void Configure(EntityTypeBuilder<GameImage> b)
    {
        b.HasIndex(x => new { x.GameId, x.Kind });
        b.HasIndex(x => x.SourceUrl);
        b.HasOne(x => x.Game).WithMany(g => g.Images).HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlaySessionConfig : IEntityTypeConfiguration<PlaySession>
{
    public void Configure(EntityTypeBuilder<PlaySession> b)
    {
        b.HasIndex(x => new { x.GameId, x.StartedAt });
        b.HasOne(x => x.Game).WithMany(g => g.Sessions).HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LibraryFolderConfig : IEntityTypeConfiguration<LibraryFolder>
{
    public void Configure(EntityTypeBuilder<LibraryFolder> b) => b.HasIndex(x => new { x.Path, x.Kind }).IsUnique();
}

internal sealed class IgnoredInstallationConfig : IEntityTypeConfiguration<IgnoredInstallation>
{
    public void Configure(EntityTypeBuilder<IgnoredInstallation> b)
    {
        b.Property(x => x.ExternalId).HasMaxLength(512);
        b.HasIndex(x => new { x.PlatformId, x.ExternalId }).IsUnique();
    }
}

internal sealed class ScanRunItemConfig : IEntityTypeConfiguration<ScanRunItem>
{
    public void Configure(EntityTypeBuilder<ScanRunItem> b)
    {
        b.HasOne(x => x.ScanRun).WithMany(r => r.Items).HasForeignKey(x => x.ScanRunId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.ScanRunId);
    }
}

internal sealed class GameConsoleConfig : IEntityTypeConfiguration<GameConsole>
{
    public void Configure(EntityTypeBuilder<GameConsole> b)
    {
        b.ToTable("Consoles");
        b.Property(x => x.Key).HasMaxLength(32);
        b.HasIndex(x => x.Key).IsUnique();
        b.HasData(SeedData.Consoles);
    }
}

internal sealed class EmulatorConsoleConfigConfig : IEntityTypeConfiguration<EmulatorConsoleConfig>
{
    public void Configure(EntityTypeBuilder<EmulatorConsoleConfig> b)
    {
        b.HasOne(x => x.Emulator).WithMany(e => e.ConsoleConfigs).HasForeignKey(x => x.EmulatorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Console).WithMany().HasForeignKey(x => x.ConsoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RomConfig : IEntityTypeConfiguration<Rom>
{
    public void Configure(EntityTypeBuilder<Rom> b)
    {
        b.HasIndex(x => x.FilePath).IsUnique();
        b.HasOne(x => x.Game).WithMany().HasForeignKey(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Console).WithMany().HasForeignKey(x => x.ConsoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StreamingProfileConfig : IEntityTypeConfiguration<StreamingProfile>
{
    public void Configure(EntityTypeBuilder<StreamingProfile> b) => b.HasData(SeedData.StreamingProfiles);
}

internal sealed class SunshineAppLinkConfig : IEntityTypeConfiguration<SunshineAppLink>
{
    public void Configure(EntityTypeBuilder<SunshineAppLink> b)
    {
        b.HasKey(x => x.GameId);
        b.HasOne(x => x.Game).WithOne().HasForeignKey<SunshineAppLink>(x => x.GameId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SettingEntryConfig : IEntityTypeConfiguration<SettingEntry>
{
    public void Configure(EntityTypeBuilder<SettingEntry> b) { b.HasKey(x => x.Key); b.Property(x => x.Key).HasMaxLength(128); }
}

internal sealed class SecretEntryConfig : IEntityTypeConfiguration<SecretEntry>
{
    public void Configure(EntityTypeBuilder<SecretEntry> b) { b.HasKey(x => x.Key); b.Property(x => x.Key).HasMaxLength(128); }
}

internal sealed class DiagnosticEventConfig : IEntityTypeConfiguration<DiagnosticEvent>
{
    public void Configure(EntityTypeBuilder<DiagnosticEvent> b)
    {
        b.HasIndex(x => x.Timestamp);
        b.HasIndex(x => new { x.Category, x.Level });
    }
}
