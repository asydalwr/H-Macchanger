namespace LocalMacStudio.Core.Models;

public enum AdapterCategory
{
    Ethernet,
    WiFi,
    Usb,
    Virtual,
    Vpn,
    Bluetooth,
    Wwan,
    Tunnel,
    Other
}

public enum MacSupportStatus
{
    Supported,
    PossiblySupported,
    Unsupported,
    Unknown
}

public enum MacChangeMode
{
    GenerateRandom,
    Custom,
    RestorePrevious,
    RestoreFactory,
    ViewInfo
}

public enum MacOperationResultStatus
{
    Success,
    Failed,
    VerificationMismatch,
    Cancelled,
    PrivilegeRequired,
    UnsupportedAdapter,
    TimedOut,
    RolledBackAfterFailure
}

public enum FactoryRestoreSupportStatus
{
    AlreadyAtFactory,
    VerifiedDriverReset,
    UnprovenPreexistingCustom,
    Unavailable
}

public enum AppLanguage
{
    Arabic,
    English
}

public enum AppThemeMode
{
    Dark,
    Light
}
