using System.Text.RegularExpressions;
using WiFiBandSelector.Resources;

namespace WiFiBandSelector;

/// <summary>Setting family exposed by an NDIS driver.</summary>
public enum SettingFamily
{
    /// <summary>Soft preference: both bands remain allowed.</summary>
    Preference,

    /// <summary>Hard lock: only one band is allowed.</summary>
    Lock,

    /// <summary>Roaming aggressiveness (handover threshold between access points).</summary>
    Roaming,

    /// <summary>Radio power saving, when the driver exposes it as an enum.</summary>
    PowerSaving,
}

/// <summary>Radio band, as inferred from a driver label.</summary>
public enum Band
{
    Band24,
    Band5,
    Band6,
}

public static class BandInfo
{
    public static string Describe(Band band) => band switch
    {
        Band.Band24 => Strings.Band24,
        Band.Band5 => Strings.Band5,
        Band.Band6 => Strings.Band6,
        _ => "?",
    };

    /// <summary>Infers a band from a driver label ("Prefer 5GHz", "2.4G Only").</summary>
    public static Band? ParseLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return null;

        var s = label.ToLowerInvariant().Replace(',', '.');

        // Check 2.4 GHz first: "2.4G" must not be read as 5 or 6 GHz.
        if (s.Contains("2.4"))
            return Band.Band24;

        if (Regex.IsMatch(s, @"(?<![\d.])6\s*(\.0)?\s*ghz"))
            return Band.Band6;
        if (Regex.IsMatch(s, @"(?<![\d.])5\s*(\.0)?\s*ghz"))
            return Band.Band5;
        if (Regex.IsMatch(s, @"(?<![\d.])6\s*g(?!hz)"))
            return Band.Band6;
        if (Regex.IsMatch(s, @"(?<![\d.])5\s*g(?!hz)"))
            return Band.Band5;

        return null;
    }

    /// <summary>Infers a band from a keyword such as "WifiProtocol_2g" or "WifiProtocol_5g".</summary>
    public static Band? ParseKeyword(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return null;

        var s = keyword.ToLowerInvariant();

        // The band is a token: "2g", "2_4g", "5g", "6g". Requiring a non-letter after
        // the digit keeps unrelated names such as "SupportMACRandom" out.
        if (Regex.IsMatch(s, @"(?<![\d])(2[._ -]?4|2)[._ -]?g(?![a-z])"))
            return Band.Band24;
        if (Regex.IsMatch(s, @"(?<![\d])5[._ -]?g(?![a-z])"))
            return Band.Band5;
        if (Regex.IsMatch(s, @"(?<![\d])6[._ -]?g(?![a-z])"))
            return Band.Band6;

        return null;
    }

    public static Band? FromFrequencyMhz(int mhz) => mhz <= 0
        ? null
        : mhz < 2500 ? Band.Band24
        : mhz < 5925 ? Band.Band5
        : Band.Band6;
}

/// <summary>One possible value of a driver parameter, as declared by the driver.</summary>
public sealed class SettingChoice
{
    public SettingChoice(string code, string label)
    {
        Code = code;
        Label = label;
        DisplayLabel = CleanLabel(label);
        Band = BandInfo.ParseLabel(label);
    }

    /// <summary>Code written to the registry ("0", "1", ...).</summary>
    public string Code { get; }

    /// <summary>Raw driver label, kept for diagnostics.</summary>
    public string Label { get; }

    /// <summary>Label without its leading number, for the menu.</summary>
    public string DisplayLabel { get; }

    public Band? Band { get; }

    private static string CleanLabel(string label)
    {
        // "1. All Band" -> "All Band"; "2.4G Only" is preserved (no space after the dot).
        var s = Regex.Replace(label, @"^\s*\d+\s*[\.\)\-:]\s+", string.Empty);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length == 0 ? label.Trim() : s;
    }
}

/// <summary>An advanced parameter read from <c>Ndi\params</c>.</summary>
public sealed class DriverParam
{
    public required string Keyword { get; init; }
    public string? ParamDesc { get; init; }
    public string? DefaultValue { get; init; }
    public bool IsEnum { get; init; }
    public IReadOnlyList<SettingChoice> Choices { get; init; } = Array.Empty<SettingChoice>();
    public string? CurrentValue { get; init; }

    public string DisplayName => string.IsNullOrWhiteSpace(ParamDesc) ? Keyword : ParamDesc!;
}

/// <summary>A parameter assigned to a family, ready to feed the menu.</summary>
public sealed class DriverSetting
{
    public SettingFamily Family { get; init; }
    public required string Keyword { get; init; }
    public required string Title { get; init; }
    public required IReadOnlyList<SettingChoice> Choices { get; init; }
    public string? DefaultCode { get; init; }

    /// <summary>Set when the lock is built from per-band radio mode parameters.</summary>
    public ProtocolLock? ProtocolLock { get; init; }

    /// <summary>True for an undocumented vendor registry value read outside the driver enum.</summary>
    public bool IsRaw { get; init; }

    /// <summary>Current code, re-read from the registry on every refresh.</summary>
    public string CurrentCode { get; internal set; } = string.Empty;

    public SettingChoice? Current => Choices.FirstOrDefault(
        c => string.Equals(c.Code, CurrentCode, StringComparison.OrdinalIgnoreCase));

    public string CurrentDisplay => Current?.DisplayLabel ?? CurrentCode;

    public Band? CurrentBand => Current?.Band;

    public SettingChoice? WithCode(string code) => Choices.FirstOrDefault(
        c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));

    public SettingChoice? FindDefault() => DefaultCode is null ? null : WithCode(DefaultCode);
}

/// <summary>One per-band radio mode parameter, used to build a hard lock.</summary>
public sealed class ProtocolSwitch
{
    public required Band Band { get; init; }
    public required string Keyword { get; init; }

    /// <summary>Driver code that turns this band's radio mode off.</summary>
    public required string DisableCode { get; init; }

    /// <summary>Driver code that keeps this band's radio mode on.</summary>
    public required string EnableCode { get; init; }

    public string CurrentValue { get; internal set; } = string.Empty;

    public bool IsEnabled => !string.Equals(CurrentValue, DisableCode, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Hard lock assembled from two or more per-band radio mode parameters: locking to a
/// band disables the radio mode of every other band. The lock is only engaged when
/// exactly one band remains enabled.
/// </summary>
public sealed class ProtocolLock
{
    public const string AllCode = "all";

    public ProtocolLock(IReadOnlyList<ProtocolSwitch> switches) => Switches = switches;

    public IReadOnlyList<ProtocolSwitch> Switches { get; }

    /// <summary>Lock code matching the current switch values, or empty when partial.</summary>
    public string Evaluate()
    {
        var enabled = Switches.Where(s => s.IsEnabled).Select(s => s.Band).Distinct().ToList();
        var disabled = Switches.Where(s => !s.IsEnabled).Select(s => s.Band).Distinct().ToList();

        if (disabled.Count == 0)
            return AllCode;

        return enabled.Count == 1 ? BandCode(enabled[0]) : string.Empty;
    }

    public static string BandCode(Band band) => band switch
    {
        Band.Band24 => "2.4",
        Band.Band5 => "5",
        Band.Band6 => "6",
        _ => string.Empty,
    };

    public static Band? BandFromCode(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "2.4" or "2,4" or "2.4g" or "2,4g" or "2g" or "24" => Band.Band24,
        "5" or "5g" => Band.Band5,
        "6" or "6g" => Band.Band6,
        _ => null,
    };
}

/// <summary>Result of classifying an adapter's parameters.</summary>
public sealed class AdapterCapabilities
{
    public DriverSetting? Preference { get; init; }
    public DriverSetting? Lock { get; init; }
    public DriverSetting? Roaming { get; init; }
    public DriverSetting? PowerSaving { get; init; }

    /// <summary>Ignored parameters and their reasons, for the diagnostic report.</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public bool IsSupported => Preference is not null || Lock is not null;

    public DriverSetting? For(SettingFamily family) => family switch
    {
        SettingFamily.Preference => Preference,
        SettingFamily.Lock => Lock,
        SettingFamily.Roaming => Roaming,
        SettingFamily.PowerSaving => PowerSaving,
        _ => null,
    };
}

/// <summary>A direct value of the adapter registry key, kept for diagnostics.</summary>
public sealed class DriverRegistryValue
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string Value { get; init; }
}

/// <summary>Snapshot of an adapter and its parameters, live or replayed from a fixture.</summary>
public sealed class DriverSnapshot
{
    public required string KeyPath { get; init; }
    public required string DriverDesc { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDate { get; init; }
    public string? InfPath { get; init; }
    public string? ProviderName { get; init; }
    public string? HardwareId { get; init; }
    public string? NetCfgInstanceId { get; init; }
    public int IfType { get; init; }
    public string? InterfaceAlias { get; set; }
    public Guid? InterfaceGuid { get; set; }
    public bool InterfaceUp { get; set; }
    public required IReadOnlyList<DriverParam> Params { get; init; }
    public IReadOnlyList<DriverRegistryValue> RegistryValues { get; init; } = Array.Empty<DriverRegistryValue>();

    public DriverParam? Find(string keyword) => Params.FirstOrDefault(
        p => string.Equals(p.Keyword, keyword, StringComparison.OrdinalIgnoreCase));

    public string DisplayName => string.IsNullOrWhiteSpace(InterfaceAlias)
        ? DriverDesc
        : $"{DriverDesc} ({InterfaceAlias})";
}

/// <summary>
/// Classifies driver parameters into three families.
/// No adapter name, value code or label is hard-coded: rules rely on the keyword
/// name (not localized) and, as a last resort, on bands mentioned in labels.
/// </summary>
public static class SettingClassifier
{
    /// <summary>Keywords that contain "band" without referring to a radio band.</summary>
    private static readonly string[] Blacklist =
    {
        "wfd", "miracast", "wol", "wake", "offload", "amsdu", "rekey",
        "txpower", "bwselection", "bandwidth",
    };

    /// <summary>Known keywords, classified directly and given priority.</summary>
    private static readonly Dictionary<string, SettingFamily> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bandselection"] = SettingFamily.Lock,
        ["preferredband"] = SettingFamily.Preference,
        ["roamingpreferredbandtype"] = SettingFamily.Preference,
        ["roamingaggressiveness"] = SettingFamily.Roaming,
        ["roamindicateth"] = SettingFamily.Roaming,
        ["lowpowerenable"] = SettingFamily.PowerSaving,
        ["powersavingmode"] = SettingFamily.PowerSaving,
    };

    /// <summary>Labels that switch a per-band radio mode off.</summary>
    private static readonly Regex DisabledLabelPattern = new(
        @"^(disabl|desactiv|désactiv|off\b|aucun|none)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Vendor registry values known to hold a power-saving switch.</summary>
    private static readonly string[] VendorPowerSavingNames = { "LpsEn" };

    public static bool IsBlacklisted(string keyword)
    {
        var k = keyword.ToLowerInvariant();
        return Blacklist.Any(k.Contains);
    }

    /// <summary>Family of a keyword, or <c>null</c> if it is unrelated to bands.</summary>
    public static SettingFamily? ClassifyKeyword(string keyword)
    {
        if (IsBlacklisted(keyword))
            return null;

        if (Known.TryGetValue(keyword, out var known))
            return known;

        var k = keyword.ToLowerInvariant();

        // Radio power saving is a safe, self-contained family. Wake-on-LAN and
        // transmit power are deliberately still rejected by the blacklist.
        if (k.Contains("lowpower") || k.Contains("powersave") ||
            k.Contains("powersaving") || k.Contains("powermanagement"))
            return SettingFamily.PowerSaving;

        // Order matters: RoamingPreferredBandType contains "roam" but controls the band.
        if (k.Contains("band") && (k.Contains("select") || k.Contains("lock")))
            return SettingFamily.Lock;
        if (k.Contains("band") && k.Contains("prefer"))
            return SettingFamily.Preference;
        if (k.Contains("roam"))
            return SettingFamily.Roaming;

        return null;
    }

    public static AdapterCapabilities Classify(
        IEnumerable<DriverParam> parameters,
        IReadOnlyList<DriverRegistryValue>? registryValues = null)
    {
        var notes = new List<string>();
        var candidates = new List<(DriverParam Param, SettingFamily Family)>();
        var unclassified = new List<DriverParam>();

        foreach (var p in parameters)
        {
            if (!p.IsEnum || p.Choices.Count < 2)
            {
                if (p.IsEnum)
                    notes.Add(Strings.NoteIgnored.FormatWith(p.Keyword, p.DisplayName));
                continue;
            }

            if (IsBlacklisted(p.Keyword))
            {
                notes.Add(Strings.NoteBlacklisted.FormatWith(p.Keyword, p.DisplayName));
                continue;
            }

            var family = ClassifyKeyword(p.Keyword);
            if (family is null)
            {
                unclassified.Add(p);
                continue;
            }

            candidates.Add((p, family.Value));
        }

        // Fallback through labels: a single unclassified parameter whose values
        // explicitly name two different bands in GHz.
        if (candidates.All(c => c.Family != SettingFamily.Preference))
        {
            var byLabel = unclassified
                .Where(p => p.Choices.Count(c => c.Band is not null) >= 2)
                .Where(p => p.Choices.Where(c => c.Band is not null).Select(c => c.Band).Distinct().Count() >= 2)
                .ToList();

            if (byLabel.Count == 1)
                candidates.Add((byLabel[0], SettingFamily.Preference));
        }

        DriverSetting? Best(SettingFamily family)
        {
            var list = candidates.Where(c => c.Family == family).ToList();
            if (list.Count == 0)
                return null;

            var chosen = list
                .OrderByDescending(c => Known.ContainsKey(c.Param.Keyword) ? 100 : 0)
                .ThenByDescending(c => c.Param.Keyword.Length <= 24 ? 10 : 0)
                .ThenBy(c => c.Param.Keyword, StringComparer.OrdinalIgnoreCase)
                .First();

            if (list.Count > 1)
            {
                var others = string.Join(", ", list.Where(c => c != chosen).Select(c => c.Param.Keyword));
                notes.Add(Strings.NoteSelected.FormatWith(chosen.Param.Keyword, FamilyName(family), others));
            }

            var setting = new DriverSetting
            {
                Family = family,
                Keyword = chosen.Param.Keyword,
                Title = chosen.Param.DisplayName,
                Choices = chosen.Param.Choices,
                DefaultCode = chosen.Param.DefaultValue,
                CurrentCode = chosen.Param.CurrentValue ?? string.Empty,
            };

            if (family == SettingFamily.Lock && setting.Choices.All(c => c.Band is null))
                notes.Add(Strings.NoteNoBandValue.FormatWith(setting.Keyword));

            return setting;
        }

        // A driver without a band-lock enum may still let the radio mode of each band
        // be switched off. Build the hard lock from those per-band parameters.
        var lockSetting = Best(SettingFamily.Lock)
                          ?? BuildProtocolLock(unclassified, notes);

        foreach (var p in unclassified)
            notes.Add(Strings.NoteUnrecognized.FormatWith(p.Keyword, p.DisplayName));

        // The enum is the intended interface; only fall back to a known vendor value
        // when the driver exposes no power-saving enum.
        var powerSaving = Best(SettingFamily.PowerSaving)
                          ?? DetectVendorPowerSaving(registryValues);

        if (powerSaving is { IsRaw: true })
            notes.Add(Strings.NoteVendorPowerSaving.FormatWith(powerSaving.Keyword, powerSaving.Title));

        return new AdapterCapabilities
        {
            Preference = Best(SettingFamily.Preference),
            Lock = lockSetting,
            Roaming = Best(SettingFamily.Roaming),
            PowerSaving = powerSaving,
            Notes = notes,
        };
    }

    /// <summary>
    /// Builds a hard lock from per-band radio mode parameters such as
    /// <c>WifiProtocol_2g</c> / <c>WifiProtocol_5g</c>. Consumed parameters are removed
    /// from <paramref name="unclassified"/> so they are not reported as unrecognized.
    /// </summary>
    private static DriverSetting? BuildProtocolLock(List<DriverParam> unclassified, List<string> notes)
    {
        var switches = new List<ProtocolSwitch>();
        var consumed = new List<DriverParam>();

        foreach (var p in unclassified)
        {
            if (!p.IsEnum || p.Choices.Count < 2)
                continue;

            var band = BandInfo.ParseKeyword(p.Keyword) ?? BandInfo.ParseLabel(p.ParamDesc);
            if (band is null || !LooksLikeRadioMode(p))
                continue;

            var disable = p.Choices.FirstOrDefault(c => IsDisabledLabel(c.DisplayLabel));
            if (disable is null)
                continue;

            var enabled = p.Choices
                .Where(c => !string.Equals(c.Code, disable.Code, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (enabled.Count == 0)
                continue;

            var enable = enabled.FirstOrDefault(c =>
                             string.Equals(c.Code, p.DefaultValue, StringComparison.OrdinalIgnoreCase))
                         ?? enabled.OrderByDescending(c => int.TryParse(c.Code, out var n) ? n : -1).First();

            if (switches.Any(s => s.Band == band))
                continue;

            switches.Add(new ProtocolSwitch
            {
                Band = band.Value,
                Keyword = p.Keyword,
                DisableCode = disable.Code,
                EnableCode = enable.Code,
                CurrentValue = p.CurrentValue ?? enable.Code,
            });
            consumed.Add(p);
        }

        if (switches.Select(s => s.Band).Distinct().Count() < 2)
            return null;

        foreach (var p in consumed)
            unclassified.Remove(p);

        switches.Sort((a, b) => a.Band.CompareTo(b.Band));
        var protocol = new ProtocolLock(switches);

        notes.Add(Strings.NoteProtocolLock.FormatWith(
            string.Join(" + ", switches.Select(s => s.Keyword))));

        var choices = switches
            .Select(s => new SettingChoice(
                ProtocolLock.BandCode(s.Band),
                Strings.MenuLockOnly.FormatWith(BandInfo.Describe(s.Band))))
            .Append(new SettingChoice(ProtocolLock.AllCode, Strings.MenuLockAllBands))
            .ToList();

        return new DriverSetting
        {
            Family = SettingFamily.Lock,
            Keyword = string.Join("/", switches.Select(s => s.Keyword)),
            Title = Strings.LockProtocolTitle,
            Choices = choices,
            DefaultCode = ProtocolLock.AllCode,
            CurrentCode = protocol.Evaluate(),
            ProtocolLock = protocol,
        };
    }

    private static bool LooksLikeRadioMode(DriverParam p)
    {
        var text = $"{p.Keyword} {p.ParamDesc}".ToLowerInvariant();
        return text.Contains("protocol") || text.Contains("mode") ||
               text.Contains("radio") || text.Contains("802.11");
    }

    private static bool IsDisabledLabel(string label) =>
        DisabledLabelPattern.IsMatch(label.Trim());

    private static DriverSetting? DetectVendorPowerSaving(IReadOnlyList<DriverRegistryValue>? registryValues)
    {
        if (registryValues is null || registryValues.Count == 0)
            return null;

        foreach (var name in VendorPowerSavingNames)
        {
            var value = registryValues.FirstOrDefault(
                v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
            if (value is null)
                continue;

            var current = value.Value.Trim();
            var choices = new List<SettingChoice>
            {
                new("0", Strings.VendorPowerSavingOff),
                new("2", Strings.VendorPowerSavingOn),
            };

            if (current.Length > 0 && current != "0" && current != "2")
                choices.Add(new SettingChoice(
                    current, Strings.VendorPowerSavingCurrent.FormatWith(current)));

            return new DriverSetting
            {
                Family = SettingFamily.PowerSaving,
                Keyword = value.Name,
                Title = VendorPowerSavingTitle(value.Name),
                Choices = choices,
                DefaultCode = "2",
                CurrentCode = current,
                IsRaw = true,
            };
        }

        return null;
    }

    private static string VendorPowerSavingTitle(string name) =>
        string.Equals(name, "LpsEn", StringComparison.OrdinalIgnoreCase)
            ? Strings.PowerSavingRealtekTitle
            : name;

    public static string FamilyName(SettingFamily family) => family switch
    {
        SettingFamily.Preference => Strings.FamilyNamePreference,
        SettingFamily.Lock => Strings.FamilyNameLock,
        SettingFamily.Roaming => Strings.FamilyNameRoaming,
        SettingFamily.PowerSaving => Strings.FamilyNamePowerSaving,
        _ => family.ToString(),
    };
}
