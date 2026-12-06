# WiFiBandSelector

A small Windows notification-area utility that switches a laptop's Wi-Fi band in two clicks:
**2.4 GHz**, **5 GHz** or **6 GHz** when the driver exposes them. It only writes advanced settings
already present in the adapter's registry key; it changes no driver or Wi-Fi profile and sends no
data anywhere.

> Target devices: two HP ProBook 440 G9 laptops used by students. Developed and verified on a
> MediaTek MT7921 adapter; classification is generic and works with other drivers. The ProBooks
> (Realtek RTL8852BE) expose a band preference, roaming and per-band radio modes; since 0.4.0
> those modes provide a hard lock and the hidden `LpsEn` power-saving value is exposed.

## Language

The application uses the Windows default UI language: **French** and **English** are supported.
Any other UI culture falls back to English. This applies to the tray menu, notifications,
messages, logs and diagnostic reports.

> The NSIS installer assistant itself is still French; only the installed application is localized.

## Installation (for students)

1. Download `WiFiBandSelector-Setup-0.4.0.exe` from the
   [Releases](https://github.com/mperreir/WiFiBandSelector/releases) page.
2. If Windows shows "Windows protected your PC", click **More info** and then **Run anyway**
   (the executable is not code-signed).
3. Run the file, answer **Yes** to the UAC prompt and then **Finish**.
4. The .NET 8 Desktop Runtime is downloaded and installed automatically if needed (an Internet
   connection is required). Otherwise use
   `WiFiBandSelector-Setup-0.4.0.exe /RUNTIME=C:\path\to\windowsdesktop-runtime-win-x64.exe`.
5. A Wi-Fi icon appears near the clock; the application starts at every logon, for all accounts.
   A **WiFiBandSelector** shortcut is also available in the Start menu.

## Usage

Click the icon (left or right click) to open the menu:

- header: selected adapter, current setting and the band actually associated;
- **Preferred band**: soft preference, both bands remain allowed;
- **Lock a band**: strict setting, offered when the driver declares a lock or per-band radio
  modes (on RTL8852BE, locking to 5 GHz disables the 2.4 GHz radio mode);
- **Roaming**: aggressiveness, with a reset to the driver default;
- **Power saving**: radio power saving, when the driver exposes it (e.g. `LowPowerEnable` on
  MediaTek); a soft reconnect follows the change, and the driver default is offered as a reset.
  A vendor value such as Realtek `LpsEn` is labelled as such, and the adapter is restarted so the
  driver reads it;
- **Reconnect now**, **Start with Windows**, **Undo last change**;
- **Diagnostic...**, **Log...**, **About**, **Exit**.

In French these entries are **Bande préférée**, **Verrouiller une bande**, **Itinérance**,
**Économie d'énergie**, **Reconnecter maintenant**, **Démarrage avec Windows**,
**Annuler la dernière modification**, **Diagnostic…**, **Journal…**, **À propos** and **Quitter**.

Wake-on-LAN and transmit power are deliberately not exposed: they are filtered out as unrelated to
radio power saving. The menu only contains settings present in the adapter's registry key; a vendor
value outside the driver `enum` is labelled as such.

After a lock, the application checks that the connection comes back within 30 seconds; otherwise
it restores the previous values and shows a warning. It also refuses to lock a band that is absent
from a non-empty network scan. A protocol-based lock records both radio-mode values, so undo puts
the opposite band back exactly as it was.

If the icon says "Restart as administrator" ("Relancer en administrateur"), the menu is read-only:
registry writes require the elevated rights provided by the scheduled task.

## Diagnostics

Menu **Diagnostic...** ("Diagnostic…"): a report is written to
`%LOCALAPPDATA%\WiFiBandSelector\`, copied to the clipboard and opened in Explorer. Send that
report (and, if needed, `%LOCALAPPDATA%\WiFiBandSelector\log.txt`) to the developer.

For a headless report:

```powershell
& "C:\Program Files\WiFiBandSelector\WiFiBandSelector.exe" /report "$env:TEMP\report.txt"
```

The report lists the adapter, its driver version, date, INF, provider and hardware ID, the
recognized families, the associated band, all `enum` values of the driver, the parameters without
an `enum` (including the current and default values) and the adapter registry values that are not
declared as parameters. Those last two sections expose vendor switches: a known one such as
Realtek `LpsEn` is offered under **Power saving**, the others stay report-only. An adapter without
a band keyword is reported as "unsupported": that is a normal result, not a bug.

For a headless write (support only, requires elevation):

```powershell
& "C:\Program Files\WiFiBandSelector\WiFiBandSelector.exe" /set preference 1 "$env:TEMP\result.txt"
```

The family is `preference`, `lock`, `roaming` or `powersaving` (the French aliases `préférence`,
`verrou`, `itinérance` and `économie` are also accepted); the code comes from the report. For a
protocol-based lock the code is `2.4`, `5`, `6` or `all`. The result (`Applied`, `Refused`, ...) is
written to the file; exit code `0` means success, `1` means failure.

## Known limitations

- **Realtek RTL8852BE**: `PreferBand` and `RegRoamLevel` are native. The hard lock is built from
  `WifiProtocol_2g`/`WifiProtocol_5g`: locking to a band disables the other band's radio mode.
  The undocumented `LpsEn` value is exposed under **Power saving** (`0` = off); it is not a driver
  `enum`, so the menu labels it as a vendor value.
- **Intel AX211**: no usable lock (`Wireless Mode` would reduce throughput); only the preference
  is offered.
- **Roaming**: without several access points on the same SSID, this setting has no effect.
- RTL8852BE instability is often caused by the driver or the low-power state. Driver updates are
  out of scope; `LpsEn = 0` can be set from **Power saving** and the adapter is restarted. Other
  vendor switches (U-APSD, selective suspend) are still not covered.
- A driver update may reset values: the application re-reads the registry each time the menu opens.
- A preference stays a preference: the driver may choose another band when the signal is weak.
- The connection drops briefly when a change is applied (a few seconds in lock mode).
- The executable is not signed: prefer a USB stick or `Unblock-File` over a OneDrive transfer.
- The scheduled task runs with "highest available" rights for the *Users* group: a standard
  account can therefore change a network setting through the application.

## Development

```powershell
git clone https://github.com/mperreir/WiFiBandSelector.git
cd WiFiBandSelector
dotnet test tests\WiFiBandSelector.Tests\WiFiBandSelector.Tests.csproj
.\build.ps1
```

`build.ps1` runs the tests, publishes x64, downloads portable NSIS 3.11 and the `inetc` plugin if
missing, then runs `makensis`. Output: `dist\WiFiBandSelector-Setup-<version>.exe`.

- `src\WiFiBandSelector\Resources\Strings.resx` (English, neutral) and `Strings.fr.resx` (French)
  hold all user-facing strings. Add the same key to both files, then reference it through the
  generated `Strings` class; use `FormatWith(...)` for templates with `{0}` placeholders.
- `tools\fixtures\*.json`: registry snapshots replayed by the tests (MediaTek, Intel, Realtek,
  exotic adapter, adapter without bands). The Realtek fixture mirrors the 6001.15.164.600 report
  received in December 2026.
- `installer\setup.nsi`: writes the scheduled-task XML in UTF-16 with BOM using the real install
  path, line by line — an NSIS variable is limited to 1024 characters and would truncate it.

## License

MIT - 2026 Matthieu Perreira Da Silva.
