using System.Globalization;
using WiFiBandSelector;

namespace WiFiBandSelector.Tests;

public sealed class DiagnosticsTests
{
    [Fact]
    public void Report_shows_driver_identity_hidden_parameters_and_raw_values()
    {
        using var culture = new UiCultureScope("en-US");

        var snapshot = new DriverSnapshot
        {
            KeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\0004",
            DriverDesc = "Realtek RTL8852BE WiFi 6 802.11ax PCIe Adapter",
            DriverVersion = "6001.15.161.600",
            DriverDate = "6-29-2024",
            InfPath = "oem12.inf",
            ProviderName = "Realtek Semiconductor Corp.",
            HardwareId = @"PCI\VEN_10EC&DEV_B852&SUBSYS_88E3103C",
            IfType = 71,
            Params = new List<DriverParam>
            {
                new()
                {
                    Keyword = "PreferBand",
                    ParamDesc = "Preferred Band",
                    DefaultValue = "0",
                    CurrentValue = "2",
                    IsEnum = true,
                    Choices = new List<SettingChoice>
                    {
                        new("0", "1. No preference"),
                        new("2", "3. 5G first"),
                    },
                },
                new()
                {
                    Keyword = "LpsEn",
                    ParamDesc = "Power Saving",
                    DefaultValue = "1",
                    CurrentValue = "1",
                    IsEnum = false,
                },
            },
            RegistryValues = new List<DriverRegistryValue>
            {
                new() { Name = "*PnPCapabilities", Kind = "DWord", Value = "24" },
            },
        };

        var report = Diagnostics.BuildReport(new[] { snapshot }, includeHostSections: false);

        Assert.Contains("Driver version: 6001.15.161.600", report, StringComparison.Ordinal);
        Assert.Contains(@"Hardware ID: PCI\VEN_10EC&DEV_B852&SUBSYS_88E3103C", report, StringComparison.Ordinal);
        Assert.Contains("Driver parameters without an enum", report, StringComparison.Ordinal);
        Assert.Contains("LpsEn", report, StringComparison.Ordinal);
        Assert.Contains("Adapter registry values not declared as parameters", report, StringComparison.Ordinal);
        Assert.Contains("*PnPCapabilities [DWord] = 24", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_states_when_no_hidden_parameter_exists()
    {
        using var culture = new UiCultureScope("en-US");

        var snapshot = new DriverSnapshot
        {
            KeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\0002",
            DriverDesc = "MediaTek Wi-Fi 6 MT7921 Wireless LAN Card",
            IfType = 71,
            Params = new List<DriverParam>
            {
                new()
                {
                    Keyword = "BandSelection",
                    ParamDesc = "Band Selection",
                    IsEnum = true,
                    Choices = new List<SettingChoice>
                    {
                        new("0", "1. All bands"),
                        new("1", "2. 2.4 GHz only"),
                    },
                },
            },
        };

        var report = Diagnostics.BuildReport(new[] { snapshot }, includeHostSections: false);

        Assert.Contains("Driver parameters without an enum", report, StringComparison.Ordinal);
        Assert.Contains("(none)", report, StringComparison.Ordinal);
        Assert.Contains("(unknown)", report, StringComparison.Ordinal);
    }

    private sealed class UiCultureScope : IDisposable
    {
        private readonly CultureInfo _previousCulture;
        private readonly CultureInfo _previousUiCulture;

        public UiCultureScope(string name)
        {
            _previousCulture = CultureInfo.CurrentCulture;
            _previousUiCulture = CultureInfo.CurrentUICulture;
            var culture = CultureInfo.GetCultureInfo(name);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _previousCulture;
            CultureInfo.CurrentUICulture = _previousUiCulture;
        }
    }
}
