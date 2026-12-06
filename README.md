# H-Macchanger

**H-Macchanger** is a standalone, native Windows desktop application (C#, .NET 10, WPF, MVVM) inspired by Linux's `macchanger`, designed for network engineers, privacy-conscious users, and authorized lab testing on adapters you own.

It inspects adapter capabilities, validates Locally Administered Unicast MAC addresses, executes changes strictly through documented Windows `NetAdapter` interfaces, verifies the live OS MAC address after execution, preserves pre-change state snapshots for reliable rollback, and logs all operations locally in SQLite.

---

## Developer & Contact Information

- **GitHub**: [https://github.com/asydalwr](https://github.com/asydalwr)
- **Phone / WhatsApp**: `+967776797221`
- **Instagram**: [riv.m4](https://instagram.com/riv.m4)
- **Facebook**: [riv.m4](https://facebook.com/riv.m4)
- **Telegram**: [@riv_m4](https://t.me/riv_m4)

---

## Key Features

- **Real Windows `NetAdapter` Execution & Verification**
  - Uses `Set-NetAdapter -MacAddress` (with documented `Set-NetAdapterAdvancedProperty` fallback only when the driver exposes a non-`NetworkAddress` keyword) and `Reset-NetAdapterAdvancedProperty` for verified driver defaults.
  - Never claims success based solely on exit code: waits for adapter reset/re-initialization, re-reads the actual OS MAC address, and verifies it matches the target.
  - Never writes arbitrary values to the Windows Registry.
- **Honest Permanent vs. Current MAC Distinction**
  - Clearly distinguishes **Permanent / Factory MAC**, **Current MAC**, **Previous MAC (Snapshot)**, and **Requested MAC**.
  - Never guesses or substitutes Current MAC as Permanent MAC if the driver does not report `PermanentAddress`.
  - Refuses to claim Factory MAC restore support if the driver lacks a documented Reset/Default metadata path.
- **Adapter Classification & Capability Analysis**
  - Identifies **Ethernet**, **Wi-Fi**, **USB Network Adapters**, **Virtual Adapters**, **VPN Adapters**, **Bluetooth PAN**, **WWAN**, and **Tunnel** interfaces.
  - Matches adapters by invariant **Interface GUID** (resilient to renames and Arabic/RTL bidi markers).
  - Excludes Virtual, VPN, Bluetooth, and WWAN adapters from default MAC changes while displaying them in the Dashboard with explicit exclusion reasons.
  - Classifies each adapter as **Supported**, **Possibly Supported**, **Unsupported**, or **Unknown** using `Get-NetAdapterAdvancedProperty` and `-AllProperties`.
- **Safe MAC Modes**
  1. **Generate Random MAC**: Cryptographically random via `RandomNumberGenerator`, strictly Unicast (`I/G = 0`) and Locally Administered (`U/L = 1`), never broadcast/multicast/all-zero/vendor-OUI.
  2. **Custom MAC**: Supports `XX-XX-XX-XX-XX-XX`, `XX:XX:XX:XX:XX:XX`, and `XXXX.XXXX.XXXX`; strictly enforces Unicast + Locally Administered addresses (blocks vendor OUI cloning).
  3. **Restore Previous MAC**: Restores the exact snapshot captured by H-Macchanger before the last modification.
  4. **Restore Factory MAC**: Available only when the driver exposes a verified `Reset-NetAdapterAdvancedProperty` default path.
  5. **View MAC Information**: Read-only inspection without modifications.
- **Connectivity & RDP Protection**
  - Detects active connectivity, Default Gateway presence, primary default route, and active **Remote Desktop (RDP TCP/3389)** sessions bound to the selected adapter.
  - Requires explicit confirmation before applying any change, blocks concurrent modifications, and notes that MAC changes do not guarantee a new IP or continuous connectivity.
- **Local SQLite History & Diagnostics**
  - Stores history and pre-change snapshots locally in `%LocalAppData%\H-Macchanger\hmacchanger.db` (via Windows `winsqlite3.dll`).
  - Rolling local logs in `%LocalAppData%\H-Macchanger\logs`.
  - Search, filter by adapter, export to CSV/JSON, delete entries, or clear history. Zero external network telemetry.
- **Bilingual RTL/LTR & Dual Theme**
  - Instant switching between **Arabic (RTL)** and **English (LTR)** and between **Dark** and **Light** themes directly from the top bar or Settings.

---

## Supported vs. Unsupported Adapters

| Adapter Type | Default Eligibility | Typical Capability | Notes |
| --- | --- | --- | --- |
| Physical Ethernet (Intel, Realtek, etc.) | Eligible | **Supported** | Typically exposes `NetworkAddress` / *Locally Administered Address*. |
| Physical USB Ethernet | Eligible | **Supported** or **Possibly Supported** | Depends on chipset driver (`NetworkAddress` support). |
| Physical Wi-Fi | Eligible | **Supported** or **Possibly Supported** | Many Windows 10/11 Wi-Fi drivers hide `NetworkAddress` (`-AllProperties`) and enforce Locally Administered nibbles (`2`, `6`, `A`, `E` as the 2nd hex digit). |
| Virtual / Hyper-V / VMware / VirtualBox | Excluded by default | **Unsupported** (Excluded) | Shown in Dashboard with exclusion reason. |
| VPN (TAP, WireGuard, Tailscale, WAN Miniport) | Excluded by default | **Unsupported** (Excluded) | Excluded to prevent breaking tunnel routing. |
| Bluetooth PAN / WWAN / Tunnels | Excluded by default | **Unsupported** (Excluded) | Excluded by safety policy. |

---

## Building, Testing & Installation

### Prerequisites
- Windows 10 (build 19041+) or Windows 11 (x64)
- .NET 10 SDK (for building from source) or .NET 10 Windows Desktop Runtime (for running)

### Restore, Build, and Test
```powershell
dotnet restore LocalMacStudio.slnx --source "$env:USERPROFILE\.nuget\packages"
dotnet build LocalMacStudio.slnx --no-restore -c Release
dotnet run --project tests/LocalMacStudio.Tests/LocalMacStudio.Tests.csproj --no-restore
```

### Build Release & `setup.exe`
```powershell
powershell -ExecutionPolicy Bypass -File .\installer\Build-Release.ps1
```
Outputs:
- Release binaries: `artifacts/Release/win-x64/H-Macchanger.exe`
- Standalone GUI Installer: `artifacts/setup.exe` and `artifacts/H-Macchanger-Setup-v1.0.0.exe`
- Installer ZIP archive: `artifacts/H-Macchanger-v1.0.0-win-x64-Installer.zip`
