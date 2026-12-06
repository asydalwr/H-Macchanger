namespace LocalMacStudio.Infrastructure.PowerShell;

/// <summary>
/// Static, auditable Windows PowerShell NetAdapter scripts.
/// All variable inputs are passed exclusively via ProcessStartInfo environment variables
/// ($env:LOCALMAC_*) and never interpolated into script text.
/// </summary>
public static class NetAdapterScripts
{
    public const string DiscoverAdaptersScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $includeAll = ($env:LOCALMAC_INCLUDE_ALL_PROPS -eq '1')
        $adapters = @(Get-NetAdapter -IncludeHidden)

        $stdProps = @()
        try { $stdProps = @(Get-NetAdapterAdvancedProperty -IncludeHidden -ErrorAction SilentlyContinue) } catch { $stdProps = @() }

        $allProps = @()
        if ($includeAll) {
            try { $allProps = @(Get-NetAdapterAdvancedProperty -IncludeHidden -AllProperties -ErrorAction SilentlyContinue) } catch { $allProps = @() }
        }

        $ipConfigs = @()
        try { $ipConfigs = @(Get-NetIPConfiguration -ErrorAction SilentlyContinue) } catch { $ipConfigs = @() }

        $primaryIfIndex = -1
        try {
            $defaultRoute = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
                Sort-Object -Property RouteMetric, InterfaceMetric |
                Select-Object -First 1
            if ($defaultRoute) { $primaryIfIndex = [int]$defaultRoute.InterfaceIndex }
        } catch { }

        $stdKeysByGuid = @{}
        foreach ($p in $stdProps) {
            $guid = ''
            if ($p.InstanceID -match '^(\{[0-9A-Fa-f\-]+\})') { $guid = $Matches[1].ToUpperInvariant() }
            if ($guid -and $p.RegistryKeyword) {
                $stdKeysByGuid["$guid::$($p.RegistryKeyword)"] = $true
            }
        }

        $propsToUse = if ($includeAll -and $allProps.Count -gt 0) { $allProps } else { $stdProps }
        $propsByGuid = @{}
        foreach ($p in $propsToUse) {
            $guid = ''
            if ($p.InstanceID -match '^(\{[0-9A-Fa-f\-]+\})') { $guid = $Matches[1].ToUpperInvariant() }
            if (-not $guid) { continue }
            if (-not $propsByGuid.ContainsKey($guid)) {
                $propsByGuid[$guid] = New-Object System.Collections.Generic.List[object]
            }
            $isHidden = -not $stdKeysByGuid.ContainsKey("$guid::$($p.RegistryKeyword)")
            $propsByGuid[$guid].Add([PSCustomObject]@{
                RegistryKeyword = [string]$p.RegistryKeyword
                DisplayName = [string]$p.DisplayName
                DisplayValue = [string]$p.DisplayValue
                RegistryValues = @($p.RegistryValue | ForEach-Object { [string]$_ })
                DefaultDisplayValue = if ($null -ne $p.DefaultDisplayValue) { [string]$p.DefaultDisplayValue } else { $null }
                DefaultRegistryValues = @($p.DefaultRegistryValue | ForEach-Object { [string]$_ })
                ValidDisplayValues = @($p.ValidDisplayValues | ForEach-Object { [string]$_ })
                ValidRegistryValues = @($p.ValidRegistryValues | ForEach-Object { [string]$_ })
                RegistryDataType = if ($null -ne $p.RegistryDataType) { [int]$p.RegistryDataType } else { $null }
                Source = if ($null -ne $p.Source) { [int]$p.Source } else { $null }
                IsHiddenInStandardView = [bool]$isHidden
            })
        }

        $ipByIfIndex = @{}
        foreach ($cfg in $ipConfigs) {
            $ipByIfIndex[[int]$cfg.InterfaceIndex] = $cfg
        }

        $wmiMfgByGuid = @{}
        try {
            Get-CimInstance -ClassName Win32_NetworkAdapter -ErrorAction SilentlyContinue |
                Where-Object { $_.GUID } |
                ForEach-Object { $wmiMfgByGuid[([string]$_.GUID).ToUpperInvariant()] = [string]$_.Manufacturer }
        } catch { }

        $result = foreach ($a in $adapters) {
            $guid = ([string]$a.InterfaceGuid).ToUpperInvariant()
            $idx = [int]$a.InterfaceIndex
            $cfg = $ipByIfIndex[$idx]

            $ipv4 = @()
            $ipv6 = @()
            $gw4 = @()
            $gw6 = @()
            if ($cfg) {
                if ($cfg.IPv4Address) { $ipv4 = @($cfg.IPv4Address | ForEach-Object { [string]$_.IPAddress }) }
                if ($cfg.IPv6Address) { $ipv6 = @($cfg.IPv6Address | ForEach-Object { [string]$_.IPAddress }) }
                if ($cfg.IPv4DefaultGateway) { $gw4 = @($cfg.IPv4DefaultGateway | ForEach-Object { [string]$_.NextHop }) }
                if ($cfg.IPv6DefaultGateway) { $gw6 = @($cfg.IPv6DefaultGateway | ForEach-Object { [string]$_.NextHop }) }
            }

            $adv = if ($propsByGuid.ContainsKey($guid)) { $propsByGuid[$guid].ToArray() } else { @() }
            $wmiMfg = if ($wmiMfgByGuid.ContainsKey($guid)) { $wmiMfgByGuid[$guid] } else { '' }

            [PSCustomObject]@{
                InterfaceGuid = $guid
                InterfaceIndex = $idx
                Name = [string]$a.Name
                InterfaceDescription = [string]$a.InterfaceDescription
                DriverProvider = if ($a.DriverProvider) { [string]$a.DriverProvider } else { $wmiMfg }
                DriverVersion = [string]$a.DriverVersion
                PnPDeviceID = [string]$a.PnPDeviceID
                MediaType = [string]$a.MediaType
                PhysicalMediaType = [string]$a.PhysicalMediaType
                NdisPhysicalMedium = [int]$a.NdisPhysicalMedium
                Status = [string]$a.Status
                MacAddress = [string]$a.MacAddress
                PermanentAddress = [string]$a.PermanentAddress
                HardwareInterface = [bool]$a.HardwareInterface
                Virtual = [bool]$a.Virtual
                ConnectorPresent = [bool]$a.ConnectorPresent
                IPv4Addresses = $ipv4
                IPv6Addresses = $ipv6
                IPv4Gateways = $gw4
                IPv6Gateways = $gw6
                IsPrimaryRoute = ($idx -eq $primaryIfIndex -and $primaryIfIndex -ge 0)
                AdvancedProperties = $adv
            }
        }

        @($result) | ConvertTo-Json -Depth 6 -Compress
        """;

    public const string GetSingleAdapterScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $targetGuid = ([string]$env:LOCALMAC_ADAPTER_GUID).ToUpperInvariant()
        $includeAll = ($env:LOCALMAC_INCLUDE_ALL_PROPS -eq '1')

        $a = Get-NetAdapter -IncludeHidden | Where-Object { ([string]$_.InterfaceGuid).ToUpperInvariant() -eq $targetGuid } | Select-Object -First 1
        if (-not $a) {
            'null'
            exit 0
        }

        $stdProps = @()
        try { $stdProps = @(Get-NetAdapterAdvancedProperty -IncludeHidden -InterfaceDescription $a.InterfaceDescription -ErrorAction SilentlyContinue) } catch { $stdProps = @() }

        $allProps = @()
        if ($includeAll) {
            try { $allProps = @(Get-NetAdapterAdvancedProperty -IncludeHidden -InterfaceDescription $a.InterfaceDescription -AllProperties -ErrorAction SilentlyContinue) } catch { $allProps = @() }
        }

        $stdKeys = @{}
        foreach ($p in $stdProps) {
            if ($p.RegistryKeyword) { $stdKeys[[string]$p.RegistryKeyword] = $true }
        }

        $propsToUse = if ($includeAll -and $allProps.Count -gt 0) { $allProps } else { $stdProps }
        $adv = foreach ($p in $propsToUse) {
            $isHidden = -not $stdKeys.ContainsKey([string]$p.RegistryKeyword)
            [PSCustomObject]@{
                RegistryKeyword = [string]$p.RegistryKeyword
                DisplayName = [string]$p.DisplayName
                DisplayValue = [string]$p.DisplayValue
                RegistryValues = @($p.RegistryValue | ForEach-Object { [string]$_ })
                DefaultDisplayValue = if ($null -ne $p.DefaultDisplayValue) { [string]$p.DefaultDisplayValue } else { $null }
                DefaultRegistryValues = @($p.DefaultRegistryValue | ForEach-Object { [string]$_ })
                ValidDisplayValues = @($p.ValidDisplayValues | ForEach-Object { [string]$_ })
                ValidRegistryValues = @($p.ValidRegistryValues | ForEach-Object { [string]$_ })
                RegistryDataType = if ($null -ne $p.RegistryDataType) { [int]$p.RegistryDataType } else { $null }
                Source = if ($null -ne $p.Source) { [int]$p.Source } else { $null }
                IsHiddenInStandardView = [bool]$isHidden
            }
        }

        $cfg = $null
        try { $cfg = Get-NetIPConfiguration -InterfaceIndex $a.InterfaceIndex -ErrorAction SilentlyContinue | Select-Object -First 1 } catch { $cfg = $null }

        $primaryIfIndex = -1
        try {
            $defaultRoute = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
                Sort-Object -Property RouteMetric, InterfaceMetric |
                Select-Object -First 1
            if ($defaultRoute) { $primaryIfIndex = [int]$defaultRoute.InterfaceIndex }
        } catch { }

        $ipv4 = @()
        $ipv6 = @()
        $gw4 = @()
        $gw6 = @()
        if ($cfg) {
            if ($cfg.IPv4Address) { $ipv4 = @($cfg.IPv4Address | ForEach-Object { [string]$_.IPAddress }) }
            if ($cfg.IPv6Address) { $ipv6 = @($cfg.IPv6Address | ForEach-Object { [string]$_.IPAddress }) }
            if ($cfg.IPv4DefaultGateway) { $gw4 = @($cfg.IPv4DefaultGateway | ForEach-Object { [string]$_.NextHop }) }
            if ($cfg.IPv6DefaultGateway) { $gw6 = @($cfg.IPv6DefaultGateway | ForEach-Object { [string]$_.NextHop }) }
        }

        [PSCustomObject]@{
            InterfaceGuid = ([string]$a.InterfaceGuid).ToUpperInvariant()
            InterfaceIndex = [int]$a.InterfaceIndex
            Name = [string]$a.Name
            InterfaceDescription = [string]$a.InterfaceDescription
            DriverProvider = [string]$a.DriverProvider
            DriverVersion = [string]$a.DriverVersion
            PnPDeviceID = [string]$a.PnPDeviceID
            MediaType = [string]$a.MediaType
            PhysicalMediaType = [string]$a.PhysicalMediaType
            NdisPhysicalMedium = [int]$a.NdisPhysicalMedium
            Status = [string]$a.Status
            MacAddress = [string]$a.MacAddress
            PermanentAddress = [string]$a.PermanentAddress
            HardwareInterface = [bool]$a.HardwareInterface
            Virtual = [bool]$a.Virtual
            ConnectorPresent = [bool]$a.ConnectorPresent
            IPv4Addresses = $ipv4
            IPv6Addresses = $ipv6
            IPv4Gateways = $gw4
            IPv6Gateways = $gw6
            IsPrimaryRoute = ([int]$a.InterfaceIndex -eq $primaryIfIndex -and $primaryIfIndex -ge 0)
            AdvancedProperties = @($adv)
        } | ConvertTo-Json -Depth 6 -Compress
        """;

    public const string ApplyMacViaSetNetAdapterScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $targetGuid = ([string]$env:LOCALMAC_ADAPTER_GUID).ToUpperInvariant()
        $mac = [string]$env:LOCALMAC_MAC_ADDRESS

        $adapter = Get-NetAdapter -IncludeHidden | Where-Object { ([string]$_.InterfaceGuid).ToUpperInvariant() -eq $targetGuid } | Select-Object -First 1
        if (-not $adapter) {
            throw "Adapter with InterfaceGuid $targetGuid was not found."
        }

        $adapter | Set-NetAdapter -MacAddress $mac -Confirm:$false -ErrorAction Stop
        """;

    public const string ApplyMacViaAdvancedPropertyScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $targetGuid = ([string]$env:LOCALMAC_ADAPTER_GUID).ToUpperInvariant()
        $keyword = [string]$env:LOCALMAC_PROP_KEYWORD
        $macBare = [string]$env:LOCALMAC_MAC_BARE

        $adapter = Get-NetAdapter -IncludeHidden | Where-Object { ([string]$_.InterfaceGuid).ToUpperInvariant() -eq $targetGuid } | Select-Object -First 1
        if (-not $adapter) {
            throw "Adapter with InterfaceGuid $targetGuid was not found."
        }

        Set-NetAdapterAdvancedProperty -InterfaceDescription $adapter.InterfaceDescription -RegistryKeyword $keyword -RegistryValue $macBare -NoRestart -ErrorAction Stop
        $adapter | Restart-NetAdapter -Confirm:$false -ErrorAction Stop
        """;

    public const string RestoreFactoryViaResetAdvancedPropertyScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $targetGuid = ([string]$env:LOCALMAC_ADAPTER_GUID).ToUpperInvariant()
        $displayName = [string]$env:LOCALMAC_PROP_DISPLAYNAME

        $adapter = Get-NetAdapter -IncludeHidden | Where-Object { ([string]$_.InterfaceGuid).ToUpperInvariant() -eq $targetGuid } | Select-Object -First 1
        if (-not $adapter) {
            throw "Adapter with InterfaceGuid $targetGuid was not found."
        }

        Reset-NetAdapterAdvancedProperty -InterfaceDescription $adapter.InterfaceDescription -DisplayName $displayName -NoRestart -ErrorAction Stop
        $adapter | Restart-NetAdapter -Confirm:$false -ErrorAction Stop
        """;

    public const string RestartAdapterScript = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $OutputEncoding = [System.Text.Encoding]::UTF8

        $targetGuid = ([string]$env:LOCALMAC_ADAPTER_GUID).ToUpperInvariant()
        $adapter = Get-NetAdapter -IncludeHidden | Where-Object { ([string]$_.InterfaceGuid).ToUpperInvariant() -eq $targetGuid } | Select-Object -First 1
        if (-not $adapter) {
            throw "Adapter with InterfaceGuid $targetGuid was not found."
        }

        $adapter | Restart-NetAdapter -Confirm:$false -ErrorAction Stop
        """;

    public const string GetExecutionPolicyScript = """
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        Get-ExecutionPolicy | Out-String
        """;
}
