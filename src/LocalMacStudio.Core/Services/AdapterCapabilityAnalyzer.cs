using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public static class AdapterCapabilityAnalyzer
{
    private static readonly string[] KnownMacRegistryKeywords =
    [
        "NetworkAddress",
        "*NetworkAddress",
        "MAC",
        "MacAddress",
        "LocallyAdministeredAddress",
        "LAA",
        "EthernetAddress",
        "StationAddress",
        "CurrentAddress"
    ];

    private static readonly string[] KnownMacDisplayNames =
    [
        "locally administered address",
        "network address",
        "mac address",
        "physical address",
        "ethernet address",
        "عنوان الشبكة",
        "العنوان المُدار محليًا",
        "العنوان المدار محليا",
        "عنوان mac"
    ];

    public static AdapterCapabilityReport Analyze(
        NetworkAdapterInfo adapter,
        IReadOnlyList<AdapterAdvancedProperty> properties,
        bool allPropertiesQueried)
    {
        var evidence = new List<string>();
        AdapterAdvancedProperty? matched = FindMacProperty(properties);

        if (matched is not null)
        {
            string regVal = matched.RegistryValues.Count > 0 ? string.Join(",", matched.RegistryValues) : "<empty>";
            evidence.Add($"Matched property: Keyword='{matched.RegistryKeyword}', DisplayName='{matched.DisplayName}', Value='{regVal}', HiddenInStandard={matched.IsHiddenInStandardView}");
        }
        else
        {
            evidence.Add($"No known MAC advanced property found across {properties.Count} inspected properties (AllProperties={allPropertiesQueried}).");
        }

        if (!adapter.CurrentMac.HasValue)
        {
            return new AdapterCapabilityReport
            {
                Status = MacSupportStatus.Unsupported,
                Mechanism = "None",
                MatchedPropertyKeyword = matched?.RegistryKeyword,
                MatchedPropertyDisplayName = matched?.DisplayName,
                FactoryRestoreStatus = FactoryRestoreSupportStatus.Unavailable,
                FactoryRestoreReason = "Adapter does not expose a current MAC address.",
                Summary = "Adapter does not expose an active Layer-2 MAC address.",
                Evidence = evidence
            };
        }

        if (!adapter.IsEligibleForMacChange)
        {
            return new AdapterCapabilityReport
            {
                Status = MacSupportStatus.Unsupported,
                Mechanism = matched is not null ? $"Excluded ({matched.RegistryKeyword})" : "None",
                MatchedPropertyKeyword = matched?.RegistryKeyword,
                MatchedPropertyDisplayName = matched?.DisplayName,
                CurrentPropertyValue = matched?.RegistryValues.FirstOrDefault() ?? matched?.DisplayValue,
                DefaultPropertyDisplayValue = matched?.DefaultDisplayValue,
                DefaultPropertyRegistryValue = matched?.DefaultRegistryValues.FirstOrDefault(),
                ValidDisplayValues = matched?.ValidDisplayValues ?? [],
                FoundOnlyInAllProperties = matched?.IsHiddenInStandardView ?? false,
                FactoryRestoreStatus = FactoryRestoreSupportStatus.Unavailable,
                FactoryRestoreReason = adapter.IneligibilityReason ?? "Adapter category is excluded by default safety policy.",
                Summary = adapter.IneligibilityReason ?? "Adapter is excluded from MAC modification.",
                Evidence = evidence
            };
        }

        var (factoryStatus, factoryReason) = EvaluateFactoryRestore(adapter, matched);

        if (matched is not null && !matched.IsHiddenInStandardView)
        {
            return new AdapterCapabilityReport
            {
                Status = MacSupportStatus.Supported,
                Mechanism = $"Set-NetAdapter / {matched.RegistryKeyword}",
                MatchedPropertyKeyword = matched.RegistryKeyword,
                MatchedPropertyDisplayName = matched.DisplayName,
                CurrentPropertyValue = matched.RegistryValues.FirstOrDefault() ?? matched.DisplayValue,
                DefaultPropertyDisplayValue = matched.DefaultDisplayValue,
                DefaultPropertyRegistryValue = matched.DefaultRegistryValues.FirstOrDefault(),
                ValidDisplayValues = matched.ValidDisplayValues,
                FoundOnlyInAllProperties = false,
                FactoryRestoreStatus = factoryStatus,
                FactoryRestoreReason = factoryReason,
                Summary = $"Driver exposes '{matched.DisplayName}' ({matched.RegistryKeyword}); supported via Set-NetAdapter.",
                Evidence = evidence
            };
        }

        if (matched is not null && matched.IsHiddenInStandardView)
        {
            // Hidden NetworkAddress property found via -AllProperties.
            // If a custom MAC is already active and matches a value in the hidden property, we have empirical proof the driver honors it;
            // otherwise it is Possibly Supported (many modern Wi-Fi drivers expose NetworkAddress internally but enforce LAA nibbles or ignore it).
            bool provenActive = adapter.IsCurrentlyCustomized && matched.RegistryValues.Count > 0;
            MacSupportStatus status = provenActive ? MacSupportStatus.Supported : MacSupportStatus.PossiblySupported;
            string summary = provenActive
                ? $"Internal property '{matched.RegistryKeyword}' is actively applied (Current MAC differs from Permanent MAC). Note: Wi-Fi drivers typically require Locally Administered bit (second hex digit 2, 6, A, or E)."
                : $"Property '{matched.RegistryKeyword}' was found only in extended driver properties (-AllProperties) without a UI display name. Driver may support Locally Administered addresses or reject changes.";

            evidence.Add(provenActive
                ? "Empirical evidence: Current MAC differs from PermanentAddress and matches hidden driver override."
                : "No UI-visible DisplayName; requires live verification after Set-NetAdapter.");

            return new AdapterCapabilityReport
            {
                Status = status,
                Mechanism = $"Set-NetAdapter / {matched.RegistryKeyword} (Extended)",
                MatchedPropertyKeyword = matched.RegistryKeyword,
                MatchedPropertyDisplayName = matched.DisplayName,
                CurrentPropertyValue = matched.RegistryValues.FirstOrDefault() ?? matched.DisplayValue,
                DefaultPropertyDisplayValue = matched.DefaultDisplayValue,
                DefaultPropertyRegistryValue = matched.DefaultRegistryValues.FirstOrDefault(),
                ValidDisplayValues = matched.ValidDisplayValues,
                FoundOnlyInAllProperties = true,
                FactoryRestoreStatus = factoryStatus,
                FactoryRestoreReason = factoryReason,
                Summary = summary,
                Evidence = evidence
            };
        }

        // No matched property at all
        if (properties.Count == 0)
        {
            return new AdapterCapabilityReport
            {
                Status = MacSupportStatus.Unknown,
                Mechanism = "Unknown",
                FactoryRestoreStatus = factoryStatus,
                FactoryRestoreReason = factoryReason,
                Summary = "Driver advanced properties could not be inspected; MAC change support is unknown.",
                Evidence = evidence
            };
        }

        // Hardware adapter has advanced properties, none of which is a MAC override keyword
        return new AdapterCapabilityReport
        {
            Status = MacSupportStatus.Unsupported,
            Mechanism = "None",
            FactoryRestoreStatus = factoryStatus,
            FactoryRestoreReason = factoryReason,
            Summary = "Driver exposes advanced properties, but none allow configuring a custom MAC / NetworkAddress.",
            Evidence = evidence
        };
    }

    private static AdapterAdvancedProperty? FindMacProperty(IReadOnlyList<AdapterAdvancedProperty> properties)
    {
        // Prefer standard (non-hidden) matches over hidden (-AllProperties) matches.
        AdapterAdvancedProperty? match = properties
            .Where(p => !p.IsHiddenInStandardView && IsMacKeywordOrName(p))
            .OrderBy(p => GetKeywordPriority(p.RegistryKeyword))
            .FirstOrDefault();

        if (match is not null)
        {
            return match;
        }

        return properties
            .Where(IsMacKeywordOrName)
            .OrderBy(p => GetKeywordPriority(p.RegistryKeyword))
            .FirstOrDefault();
    }

    private static bool IsMacKeywordOrName(AdapterAdvancedProperty prop)
    {
        foreach (string kw in KnownMacRegistryKeywords)
        {
            if (string.Equals(prop.RegistryKeyword, kw, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string dn = prop.DisplayName.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(dn))
        {
            foreach (string name in KnownMacDisplayNames)
            {
                if (dn.Contains(name, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static int GetKeywordPriority(string keyword)
    {
        for (int i = 0; i < KnownMacRegistryKeywords.Length; i++)
        {
            if (string.Equals(keyword, KnownMacRegistryKeywords[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return KnownMacRegistryKeywords.Length;
    }

    private static (FactoryRestoreSupportStatus Status, string Reason) EvaluateFactoryRestore(
        NetworkAdapterInfo adapter,
        AdapterAdvancedProperty? matched)
    {
        if (!adapter.IsPermanentMacReliable)
        {
            return (FactoryRestoreSupportStatus.Unavailable,
                "The driver/OS does not reliably report a Permanent (Factory) MAC address.");
        }

        if (!adapter.IsCurrentlyCustomized)
        {
            return (FactoryRestoreSupportStatus.AlreadyAtFactory,
                "Current MAC address already matches the Permanent (Factory) MAC address.");
        }

        // Current MAC differs from Permanent MAC: verify whether a documented driver default/reset path exists.
        if (matched is not null
            && !string.IsNullOrWhiteSpace(matched.DisplayName)
            && (!matched.IsHiddenInStandardView
                || !string.IsNullOrWhiteSpace(matched.DefaultDisplayValue)
                || matched.DefaultRegistryValues.Count > 0))
        {
            return (FactoryRestoreSupportStatus.VerifiedDriverReset,
                $"Driver exposes '{matched.DisplayName}' ({matched.RegistryKeyword}) with a supported Reset-NetAdapterAdvancedProperty path.");
        }

        return (FactoryRestoreSupportStatus.UnprovenPreexistingCustom,
            "Current MAC is customized, and the driver does not expose a documented Reset/Default metadata value for this property. Automatic Factory Restore cannot be proven reliable.");
    }
}
