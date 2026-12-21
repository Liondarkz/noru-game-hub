namespace Noru.Core.Domain;

public enum PlatformKind { PcStore = 0, Manual = 1, Emulated = 2 }

public enum InstallState { Unknown = 0, Installed = 1, Missing = 2, NotInstalled = 3 }

public enum InstallationStatus { Present = 0, Missing = 1, Moved = 2, Unconfirmed = 3 }

public enum ImageKind { Cover = 0, Banner = 1, Background = 2, Logo = 3, Icon = 4 }

public enum ImageSource { Unknown = 0, SteamGridDb = 1, SteamCdn = 2, Libretro = 3, User = 4 }

public enum PlayMode { Local = 0, Tv = 1 }

public enum SessionEndReason { Running = 0, Exited = 1, NotDetected = 2, AppClosed = 3 }

public enum LibraryFolderKind { PcGames = 0, Roms = 1 }

public enum ScanTrigger { Manual = 0, Scheduled = 1, Startup = 2 }

public enum ScanStatus { Running = 0, Completed = 1, CompletedWithErrors = 2, Failed = 3, Cancelled = 4 }

public enum ScanItemAction { Added = 0, Updated = 1, Moved = 2, Missing = 3, NeedsConfirmation = 4, Error = 5, PossibleDuplicate = 6, Reinstalled = 7, Warning = 8 }

public enum ControllerMappingScope { BigPicture = 0, Emulator = 1 }

public enum CodecPreference { Hevc = 0, H264 = 1, Av1 = 2 }

public enum CompatibilityStatus { Unknown = 0, Compatible = 1, NeedsVerification = 2, NotRecommended = 3, Incompatible = 4 }

public enum DiagnosticLevel { Information = 0, Warning = 1, Error = 2 }
