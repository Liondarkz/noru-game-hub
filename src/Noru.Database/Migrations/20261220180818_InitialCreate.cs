using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Noru.Database.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Consoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Key = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Manufacturer = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DefaultExtensions = table.Column<string>(type: "TEXT", nullable: false),
                    IsUserDefined = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Consoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ControllerMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    Scope = table.Column<int>(type: "INTEGER", nullable: false),
                    MappingJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ControllerMappings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    Message = table.Column<string>(type: "TEXT", nullable: false),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: true),
                    DataJson = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Emulators",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    ExecutablePath = table.Column<string>(type: "TEXT", nullable: false),
                    ProfileKey = table.Column<string>(type: "TEXT", nullable: true),
                    Version = table.Column<string>(type: "TEXT", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Emulators", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Genres",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Genres", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LibraryFolders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Path = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Recursive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LibraryFolders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Platforms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Key = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Platforms", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Trigger = table.Column<int>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    FinishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Found = table.Column<int>(type: "INTEGER", nullable: false),
                    Added = table.Column<int>(type: "INTEGER", nullable: false),
                    Updated = table.Column<int>(type: "INTEGER", nullable: false),
                    Moved = table.Column<int>(type: "INTEGER", nullable: false),
                    Missing = table.Column<int>(type: "INTEGER", nullable: false),
                    Errors = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Secrets",
                columns: table => new
                {
                    Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    ProtectedValue = table.Column<byte[]>(type: "BLOB", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Secrets", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    ValueJson = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "StreamingDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Manufacturer = table.Column<string>(type: "TEXT", nullable: true),
                    Model = table.Column<string>(type: "TEXT", nullable: true),
                    OperatingSystem = table.Column<string>(type: "TEXT", nullable: true),
                    OperatingSystemVersion = table.Column<string>(type: "TEXT", nullable: true),
                    IpAddress = table.Column<string>(type: "TEXT", nullable: true),
                    MaxWidth = table.Column<int>(type: "INTEGER", nullable: true),
                    MaxHeight = table.Column<int>(type: "INTEGER", nullable: true),
                    SupportedFps = table.Column<string>(type: "TEXT", nullable: true),
                    SupportsH264 = table.Column<bool>(type: "INTEGER", nullable: true),
                    SupportsHevc = table.Column<bool>(type: "INTEGER", nullable: true),
                    SupportsAv1 = table.Column<bool>(type: "INTEGER", nullable: true),
                    MoonlightClient = table.Column<string>(type: "TEXT", nullable: true),
                    ControllerType = table.Column<string>(type: "TEXT", nullable: true),
                    EthernetMbps = table.Column<int>(type: "INTEGER", nullable: true),
                    CompatibilityStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    LastCheckedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StreamingDevices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StreamingProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    Fps = table.Column<int>(type: "INTEGER", nullable: false),
                    BitrateKbps = table.Column<int>(type: "INTEGER", nullable: false),
                    MinBitrateKbps = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxBitrateKbps = table.Column<int>(type: "INTEGER", nullable: false),
                    CodecPreference = table.Column<int>(type: "INTEGER", nullable: false),
                    FallbackCodec = table.Column<int>(type: "INTEGER", nullable: false),
                    Encoder = table.Column<string>(type: "TEXT", nullable: false),
                    AudioChannels = table.Column<int>(type: "INTEGER", nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StreamingProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Games",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    SortTitle = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    OriginalTitle = table.Column<string>(type: "TEXT", nullable: true),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    Developer = table.Column<string>(type: "TEXT", nullable: true),
                    Publisher = table.Column<string>(type: "TEXT", nullable: true),
                    ReleaseDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    IsFavorite = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                    InstallState = table.Column<int>(type: "INTEGER", nullable: false),
                    PlaytimeSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    PlayCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastPlayedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    AddedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    ConsoleId = table.Column<int>(type: "INTEGER", nullable: true),
                    MetadataLocked = table.Column<bool>(type: "INTEGER", nullable: false),
                    SteamGridDbId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Games", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Games_Consoles_ConsoleId",
                        column: x => x.ConsoleId,
                        principalTable: "Consoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "EmulatorConsoleConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EmulatorId = table.Column<int>(type: "INTEGER", nullable: false),
                    ConsoleId = table.Column<int>(type: "INTEGER", nullable: false),
                    ArgumentsTemplate = table.Column<string>(type: "TEXT", nullable: false),
                    Extensions = table.Column<string>(type: "TEXT", nullable: false),
                    RomDirectories = table.Column<string>(type: "TEXT", nullable: false),
                    BiosPath = table.Column<string>(type: "TEXT", nullable: true),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmulatorConsoleConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmulatorConsoleConfigs_Consoles_ConsoleId",
                        column: x => x.ConsoleId,
                        principalTable: "Consoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmulatorConsoleConfigs_Emulators_EmulatorId",
                        column: x => x.EmulatorId,
                        principalTable: "Emulators",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ScanRunItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ScanRunId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstallationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Action = table.Column<int>(type: "INTEGER", nullable: false),
                    Detail = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanRunItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScanRunItems_ScanRuns_ScanRunId",
                        column: x => x.ScanRunId,
                        principalTable: "ScanRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GameGenres",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GenreId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameGenres", x => new { x.GameId, x.GenreId });
                    table.ForeignKey(
                        name: "FK_GameGenres_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GameGenres_Genres_GenreId",
                        column: x => x.GenreId,
                        principalTable: "Genres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GameImages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Source = table.Column<int>(type: "INTEGER", nullable: false),
                    SourceUrl = table.Column<string>(type: "TEXT", nullable: true),
                    LocalPath = table.Column<string>(type: "TEXT", nullable: false),
                    Sha256 = table.Column<string>(type: "TEXT", nullable: true),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    IsSelected = table.Column<bool>(type: "INTEGER", nullable: false),
                    FetchedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameImages_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GameInstallations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlatformId = table.Column<int>(type: "INTEGER", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    InstallPath = table.Column<string>(type: "TEXT", nullable: true),
                    ExecutablePath = table.Column<string>(type: "TEXT", nullable: true),
                    WorkingDirectory = table.Column<string>(type: "TEXT", nullable: true),
                    Arguments = table.Column<string>(type: "TEXT", nullable: true),
                    RunAsAdmin = table.Column<bool>(type: "INTEGER", nullable: false),
                    LaunchUri = table.Column<string>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Confidence = table.Column<double>(type: "REAL", nullable: false),
                    FirstSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastScanRunId = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameInstallations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameInstallations_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GameInstallations_Platforms_PlatformId",
                        column: x => x.PlatformId,
                        principalTable: "Platforms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlaySessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InstallationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    EndedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    DurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    Mode = table.Column<int>(type: "INTEGER", nullable: false),
                    EndReason = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlaySessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlaySessions_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Roms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConsoleId = table.Column<int>(type: "INTEGER", nullable: false),
                    FilePath = table.Column<string>(type: "TEXT", nullable: false),
                    FileSize = table.Column<long>(type: "INTEGER", nullable: false),
                    Crc32 = table.Column<string>(type: "TEXT", nullable: true),
                    EmulatorConfigOverrideId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Roms_Consoles_ConsoleId",
                        column: x => x.ConsoleId,
                        principalTable: "Consoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Roms_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SunshineAppLinks",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SunshineAppName = table.Column<string>(type: "TEXT", nullable: false),
                    SyncedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSyncHash = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SunshineAppLinks", x => x.GameId);
                    table.ForeignKey(
                        name: "FK_SunshineAppLinks_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Consoles",
                columns: new[] { "Id", "DefaultExtensions", "IsUserDefined", "Key", "Manufacturer", "Name" },
                values: new object[,]
                {
                    { 1, ".nes;.zip;.7z", false, "nes", "Nintendo", "NES" },
                    { 2, ".sfc;.smc;.zip;.7z", false, "snes", "Nintendo", "Super Nintendo" },
                    { 3, ".n64;.z64;.v64;.zip;.7z", false, "n64", "Nintendo", "Nintendo 64" },
                    { 4, ".gb;.zip;.7z", false, "gb", "Nintendo", "Game Boy" },
                    { 5, ".gbc;.zip;.7z", false, "gbc", "Nintendo", "Game Boy Color" },
                    { 6, ".gba;.zip;.7z", false, "gba", "Nintendo", "Game Boy Advance" },
                    { 7, ".nds;.zip;.7z", false, "nds", "Nintendo", "Nintendo DS" },
                    { 8, ".3ds;.cci;.cxi;.3dsx", false, "3ds", "Nintendo", "Nintendo 3DS" },
                    { 9, ".iso;.gcm;.rvz;.ciso", false, "gamecube", "Nintendo", "GameCube" },
                    { 10, ".iso;.wbfs;.rvz;.wad", false, "wii", "Nintendo", "Wii" },
                    { 11, ".wua;.wud;.wux;.rpx", false, "wiiu", "Nintendo", "Wii U" },
                    { 12, ".nsp;.xci", false, "switch", "Nintendo", "Nintendo Switch" },
                    { 13, ".cue;.chd;.pbp;.m3u;.iso", false, "ps1", "Sony", "PlayStation" },
                    { 14, ".iso;.chd;.cso;.bin", false, "ps2", "Sony", "PlayStation 2" },
                    { 15, ".iso;.pkg", false, "ps3", "Sony", "PlayStation 3" },
                    { 16, ".iso;.cso;.pbp;.chd", false, "psp", "Sony", "PSP" },
                    { 17, ".vpk;.zip", false, "psvita", "Sony", "PS Vita" },
                    { 18, ".iso;.xiso", false, "xbox", "Microsoft", "Xbox" },
                    { 19, ".iso;.xex;.zar", false, "xbox360", "Microsoft", "Xbox 360" },
                    { 20, ".sms;.zip;.7z", false, "mastersystem", "Sega", "Master System" },
                    { 21, ".md;.gen;.smd;.bin;.zip;.7z", false, "megadrive", "Sega", "Mega Drive" },
                    { 22, ".cue;.chd;.iso", false, "segacd", "Sega", "Sega CD" },
                    { 23, ".cue;.chd;.iso", false, "saturn", "Sega", "Saturn" },
                    { 24, ".gdi;.cdi;.chd", false, "dreamcast", "Sega", "Dreamcast" },
                    { 25, ".zip;.7z;.chd", false, "arcade", "Arcade", "Arcade / MAME" },
                    { 26, ".zip;.7z", false, "neogeo", "SNK", "Neo Geo" }
                });

            migrationBuilder.InsertData(
                table: "Platforms",
                columns: new[] { "Id", "Key", "Kind", "Name" },
                values: new object[,]
                {
                    { 1, "steam", 0, "Steam" },
                    { 2, "epic", 0, "Epic Games Store" },
                    { 3, "gog", 0, "GOG Galaxy" },
                    { 4, "ubisoft", 0, "Ubisoft Connect" },
                    { 5, "ea", 0, "EA App" },
                    { 6, "battlenet", 0, "Battle.net" },
                    { 7, "xbox", 0, "Xbox / Microsoft Store" },
                    { 8, "riot", 0, "Riot Games" },
                    { 9, "rockstar", 0, "Rockstar Games Launcher" },
                    { 10, "manual", 1, "Manual / Independente" },
                    { 11, "emulated", 2, "Emulação" }
                });

            migrationBuilder.InsertData(
                table: "StreamingProfiles",
                columns: new[] { "Id", "AudioChannels", "BitrateKbps", "CodecPreference", "Encoder", "FallbackCodec", "Fps", "Height", "IsDefault", "MaxBitrateKbps", "MinBitrateKbps", "Name", "Width" },
                values: new object[] { 1, 2, 30000, 0, "amdvce", 1, 60, 1080, true, 50000, 10000, "NORU TV — LOW LATENCY 1080P60", 1920 });

            migrationBuilder.CreateIndex(
                name: "IX_Consoles_Key",
                table: "Consoles",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticEvents_Category_Level",
                table: "DiagnosticEvents",
                columns: new[] { "Category", "Level" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticEvents_Timestamp",
                table: "DiagnosticEvents",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_EmulatorConsoleConfigs_ConsoleId",
                table: "EmulatorConsoleConfigs",
                column: "ConsoleId");

            migrationBuilder.CreateIndex(
                name: "IX_EmulatorConsoleConfigs_EmulatorId",
                table: "EmulatorConsoleConfigs",
                column: "EmulatorId");

            migrationBuilder.CreateIndex(
                name: "IX_GameGenres_GenreId",
                table: "GameGenres",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_GameImages_GameId_Kind",
                table: "GameImages",
                columns: new[] { "GameId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_GameImages_SourceUrl",
                table: "GameImages",
                column: "SourceUrl");

            migrationBuilder.CreateIndex(
                name: "IX_GameInstallations_GameId",
                table: "GameInstallations",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_GameInstallations_PlatformId_ExternalId",
                table: "GameInstallations",
                columns: new[] { "PlatformId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Games_AddedAt",
                table: "Games",
                column: "AddedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Games_ConsoleId",
                table: "Games",
                column: "ConsoleId");

            migrationBuilder.CreateIndex(
                name: "IX_Games_IsFavorite",
                table: "Games",
                column: "IsFavorite");

            migrationBuilder.CreateIndex(
                name: "IX_Games_IsHidden",
                table: "Games",
                column: "IsHidden");

            migrationBuilder.CreateIndex(
                name: "IX_Games_LastPlayedAt",
                table: "Games",
                column: "LastPlayedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Games_SortTitle",
                table: "Games",
                column: "SortTitle");

            migrationBuilder.CreateIndex(
                name: "IX_Genres_Name",
                table: "Genres",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LibraryFolders_Path_Kind",
                table: "LibraryFolders",
                columns: new[] { "Path", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Platforms_Key",
                table: "Platforms",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlaySessions_GameId_StartedAt",
                table: "PlaySessions",
                columns: new[] { "GameId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Roms_ConsoleId",
                table: "Roms",
                column: "ConsoleId");

            migrationBuilder.CreateIndex(
                name: "IX_Roms_FilePath",
                table: "Roms",
                column: "FilePath",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roms_GameId",
                table: "Roms",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_ScanRunItems_ScanRunId",
                table: "ScanRunItems",
                column: "ScanRunId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ControllerMappings");

            migrationBuilder.DropTable(
                name: "DiagnosticEvents");

            migrationBuilder.DropTable(
                name: "EmulatorConsoleConfigs");

            migrationBuilder.DropTable(
                name: "GameGenres");

            migrationBuilder.DropTable(
                name: "GameImages");

            migrationBuilder.DropTable(
                name: "GameInstallations");

            migrationBuilder.DropTable(
                name: "LibraryFolders");

            migrationBuilder.DropTable(
                name: "PlaySessions");

            migrationBuilder.DropTable(
                name: "Roms");

            migrationBuilder.DropTable(
                name: "ScanRunItems");

            migrationBuilder.DropTable(
                name: "Secrets");

            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropTable(
                name: "StreamingDevices");

            migrationBuilder.DropTable(
                name: "StreamingProfiles");

            migrationBuilder.DropTable(
                name: "SunshineAppLinks");

            migrationBuilder.DropTable(
                name: "Emulators");

            migrationBuilder.DropTable(
                name: "Genres");

            migrationBuilder.DropTable(
                name: "Platforms");

            migrationBuilder.DropTable(
                name: "ScanRuns");

            migrationBuilder.DropTable(
                name: "Games");

            migrationBuilder.DropTable(
                name: "Consoles");
        }
    }
}
