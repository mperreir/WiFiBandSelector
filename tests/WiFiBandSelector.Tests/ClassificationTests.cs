using WiFiBandSelector;
using WiFiBandSelector.Resources;

namespace WiFiBandSelector.Tests;

public sealed class ClassificationTests
{
    [Theory]
    [InlineData("mediatek-mt7921", "PreferredBand", "BandSelection", "RoamIndicateTh", "LowPowerEnable")]
    [InlineData("intel-ax211", "RoamingPreferredBandType", null, "RoamingAggressiveness", null)]
    [InlineData("realtek-rtl8852be", "PreferBand", "WifiProtocol_2g/WifiProtocol_5g", "RegRoamLevel", "LpsEn")]
    [InlineData("exotic-band-mode", "RadioMode", null, null, null)]
    [InlineData("no-band", null, null, "RoamingAggressiveness", null)]
    public void Fixture_is_classified_as_expected(
        string fixture, string? preference, string? lockKeyword, string? roaming, string? powerSaving)
    {
        var snapshot = Fixture.Load(fixture);
        var capabilities = SettingClassifier.Classify(snapshot.Params, snapshot.RegistryValues);

        Assert.Equal(preference, capabilities.Preference?.Keyword);
        Assert.Equal(lockKeyword, capabilities.Lock?.Keyword);
        Assert.Equal(roaming, capabilities.Roaming?.Keyword);
        Assert.Equal(powerSaving, capabilities.PowerSaving?.Keyword);
        Assert.Equal(preference is not null || lockKeyword is not null, capabilities.IsSupported);
    }

    [Fact]
    public void MediaTek_lists_all_three_bands_without_a_capability_heuristic()
    {
        var capabilities = SettingClassifier.Classify(Fixture.Load("mediatek-mt7921").Params);

        Assert.Equal(Band.Band24, capabilities.Preference!.WithCode("1")!.Band);
        Assert.Equal(Band.Band5, capabilities.Preference.WithCode("2")!.Band);
        Assert.Equal(Band.Band6, capabilities.Preference.WithCode("3")!.Band);

        // This driver's lock does not expose the 6 GHz band: do not invent it.
        Assert.Equal(new Band?[] { null, Band.Band24, Band.Band5 },
            capabilities.Lock!.Choices.Select(c => c.Band).ToArray());
    }

    [Fact]
    public void Blacklisted_parameters_are_reported_once()
    {
        var capabilities = SettingClassifier.Classify(Fixture.Load("mediatek-mt7921").Params);

        Assert.Contains(
            Strings.NoteBlacklisted.FormatWith("AMSDURx", "AMSDU Rx"),
            capabilities.Notes);
        Assert.DoesNotContain(
            capabilities.Notes,
            n => n.Contains("WfdGOOperatingChannel", StringComparison.Ordinal)
                 && n.Contains(SettingClassifier.FamilyName(SettingFamily.Preference), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("WfdGOOperatingChannel")]
    [InlineData("BWSelection6G")]
    [InlineData("DisableWakeOnPattern")]
    [InlineData("AMSDUTx")]
    [InlineData("TxPowerLevel")]
    public void Keywords_without_radio_band_meaning_are_excluded(string keyword)
    {
        Assert.True(SettingClassifier.IsBlacklisted(keyword));
        Assert.Null(SettingClassifier.ClassifyKeyword(keyword));
    }

    [Fact]
    public void Intel_wireless_mode_is_not_taken_for_a_band_lock()
    {
        var capabilities = SettingClassifier.Classify(Fixture.Load("intel-ax211").Params);
        Assert.Null(capabilities.Lock);
        Assert.Null(SettingClassifier.ClassifyKeyword("WirelessMode"));
    }

    [Fact]
    public void Current_and_default_codes_come_from_the_registry_snapshot()
    {
        var capabilities = SettingClassifier.Classify(Fixture.Load("mediatek-mt7921").Params);

        Assert.Equal("2", capabilities.Preference!.CurrentCode);
        Assert.Equal("2", capabilities.Preference.DefaultCode);
        Assert.Equal("Préférer la bande 5 GHz", capabilities.Preference.CurrentDisplay);
        Assert.Equal("0", capabilities.Lock!.CurrentCode);
    }

    [Fact]
    public void A_parameter_with_a_single_choice_is_ignored()
    {
        var param = new DriverParam
        {
            Keyword = "PreferredBand",
            ParamDesc = "Bande privilégiée",
            IsEnum = true,
            CurrentValue = "0",
            Choices = new[] { new SettingChoice("0", "Aucune préférence") },
        };

        var capabilities = SettingClassifier.Classify(new[] { param });
        Assert.Null(capabilities.Preference);
        Assert.Contains(
            Strings.NoteIgnored.FormatWith("PreferredBand", "Bande privilégiée"),
            capabilities.Notes);
    }

    [Fact]
    public void Power_saving_is_exposed_from_the_driver_enum()
    {
        var capabilities = SettingClassifier.Classify(Fixture.Load("mediatek-mt7921").Params);
        var power = capabilities.PowerSaving!;

        Assert.Equal(SettingFamily.PowerSaving, power.Family);
        Assert.Equal("Power Saving", power.Title);
        Assert.Equal(new[] { "0", "1" }, power.Choices.Select(c => c.Code).ToArray());
        Assert.Equal("1", power.CurrentCode);
        Assert.Equal("1", power.DefaultCode);
        Assert.Equal("Auto", power.CurrentDisplay);
        Assert.Equal("Auto", power.FindDefault()!.DisplayLabel);
        Assert.All(power.Choices, choice => Assert.Null(choice.Band));
    }

    [Theory]
    [InlineData("LowPowerEnable")]
    [InlineData("PowerSaveMode")]
    [InlineData("PowerSavingMode")]
    [InlineData("WirelessPowerManagement")]
    public void Power_saving_keywords_are_recognized(string keyword)
    {
        Assert.Equal(SettingFamily.PowerSaving, SettingClassifier.ClassifyKeyword(keyword));
    }

    [Theory]
    [InlineData("DisableWakeOnMagic")]
    [InlineData("DisableWakeOnPattern")]
    [InlineData("WakeOnLan")]
    [InlineData("TxPowerLevel")]
    [InlineData("MaxTxPower")]
    public void Wake_and_transmit_power_stay_excluded(string keyword)
    {
        Assert.True(SettingClassifier.IsBlacklisted(keyword));
        Assert.Null(SettingClassifier.ClassifyKeyword(keyword));
    }

    [Fact]
    public void Realtek_radio_modes_provide_a_hard_lock()
    {
        var snapshot = Fixture.Load("realtek-rtl8852be");
        var lockSetting = SettingClassifier.Classify(snapshot.Params, snapshot.RegistryValues).Lock!;

        Assert.Equal(SettingFamily.Lock, lockSetting.Family);
        Assert.Equal(Strings.LockProtocolTitle, lockSetting.Title);
        Assert.Equal(new[] { "2.4", "5", "all" }, lockSetting.Choices.Select(c => c.Code).ToArray());
        Assert.Equal(new Band?[] { Band.Band24, Band.Band5, null },
            lockSetting.Choices.Select(c => c.Band).ToArray());
        Assert.Equal("all", lockSetting.CurrentCode);
        Assert.Null(lockSetting.CurrentBand);

        var protocol = lockSetting.ProtocolLock!;
        Assert.Equal(2, protocol.Switches.Count);
        Assert.Equal(new[] { "WifiProtocol_2g", "WifiProtocol_5g" },
            protocol.Switches.Select(s => s.Keyword).ToArray());
        Assert.Equal("45", protocol.Switches[0].EnableCode);
        Assert.Equal("58", protocol.Switches[1].EnableCode);
    }

    [Fact]
    public void Disabling_the_other_band_engages_the_protocol_lock()
    {
        var snapshot = Fixture.Load("realtek-rtl8852be");
        var lockSetting = SettingClassifier.Classify(snapshot.Params, snapshot.RegistryValues).Lock!;
        var protocol = lockSetting.ProtocolLock!;

        var band24 = protocol.Switches.Single(s => s.Band == Band.Band24);
        band24.CurrentValue = band24.DisableCode;
        lockSetting.CurrentCode = protocol.Evaluate();

        Assert.Equal("5", lockSetting.CurrentCode);
        Assert.Equal(Band.Band5, lockSetting.CurrentBand);
        Assert.Equal(
            Strings.MenuLockOnly.FormatWith(BandInfo.Describe(Band.Band5)),
            lockSetting.Current!.DisplayLabel);
    }

    [Fact]
    public void A_single_radio_mode_is_not_a_band_lock()
    {
        var param = new DriverParam
        {
            Keyword = "WifiProtocol_5g",
            ParamDesc = "5G Mode sans fil",
            DefaultValue = "58",
            CurrentValue = "58",
            IsEnum = true,
            Choices = new[]
            {
                new SettingChoice("0", "Desactiver"),
                new SettingChoice("58", "IEEE 802.11a/n/ac/ax"),
            },
        };

        var capabilities = SettingClassifier.Classify(new[] { param });
        Assert.Null(capabilities.Lock);
    }

    [Fact]
    public void Vendor_power_saving_value_is_exposed_only_without_an_enum()
    {
        var snapshot = Fixture.Load("realtek-rtl8852be");
        var power = SettingClassifier.Classify(snapshot.Params, snapshot.RegistryValues).PowerSaving!;

        Assert.True(power.IsRaw);
        Assert.Equal("LpsEn", power.Keyword);
        Assert.Equal(Strings.PowerSavingRealtekTitle, power.Title);
        Assert.Equal(new[] { "0", "2" }, power.Choices.Select(c => c.Code).ToArray());
        Assert.Equal("2", power.CurrentCode);
        Assert.Equal("2", power.DefaultCode);
        Assert.Equal("2", power.Current!.Code);
    }

    [Fact]
    public void An_enum_power_saving_setting_wins_over_the_vendor_value()
    {
        var snapshot = Fixture.Load("mediatek-mt7921");
        var values = new[]
        {
            new DriverRegistryValue { Name = "LpsEn", Kind = "String", Value = "2" },
        };

        var power = SettingClassifier.Classify(snapshot.Params, values).PowerSaving!;

        Assert.False(power.IsRaw);
        Assert.Equal("LowPowerEnable", power.Keyword);
    }

    [Fact]
    public void An_unexpected_vendor_value_stays_selectable()
    {
        var snapshot = Fixture.Load("realtek-rtl8852be");
        var values = new[]
        {
            new DriverRegistryValue { Name = "LpsEn", Kind = "String", Value = "5" },
        };

        var power = SettingClassifier.Classify(snapshot.Params, values).PowerSaving!;

        Assert.Equal(new[] { "0", "2", "5" }, power.Choices.Select(c => c.Code).ToArray());
        Assert.Equal("5", power.CurrentCode);
    }
}
