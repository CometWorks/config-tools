# PulsarConfig

PulsarConfig is an Avalonia desktop application for configuring, launching,
installing and managing Pulsar on Windows x64 and Linux x64, for Space Engineers
1 and 2. MagnetarConfig retains its terminal UI for SSH administration.

Download `PulsarConfig-win-x64.exe` or `PulsarConfig-linux-x64.bin` from the
[config-tools releases](https://github.com/CometWorks/config-tools/releases).
Windows opens a normal application window without a console. On Linux, make the
file executable (`chmod +x PulsarConfig-linux-x64.bin`) and run it from your
file manager or a terminal. A graphical session with X11/XWayland and the usual
font/rendering libraries is needed; headless CLI commands still work without it.
The tool includes its own .NET runtime. Run as your Steam user, without sudo.

## Install Pulsar

New installations open a guided wizard: welcome → game → Steam method → location
→ review/install → finish. Back keeps your choices, and no installation starts
until you choose **Install Pulsar** on the review step. **I already have Pulsar**
opens discovery and a folder picker. Existing installations open the dashboard;
**Manage Pulsar** remains available for updates, uninstall and advanced operations.

The desktop uses the CometWorks cyan accent, charcoal/off-white surfaces, DM Sans
body text, Manrope headings and shared brand mark, matching Quasar and Nebula.

Choose one of the two installation methods:

- **Launch argument option** installs Pulsar and displays the command to copy
  into the game's Steam **Properties → General → Launch Options**. For SE1 it
  uses `Interim.exe`/`Interim.bin`; for SE2 it uses `Modern.exe`/`Modern.bin`.
  Preserve `%command%` and put extra game arguments after it. This method needs
  a separate x64 .NET 10 runtime to run Pulsar; the tool's own runtime is private.
- **Install as Steam compatibility tool** registers this installation with the
  chosen Steam client and installs a private .NET 10 runtime for Pulsar. This
  method is available on Windows and Linux, with platform-specific launchers and
  manifests. Windows client discovery/launch remains to be verified on a real
  Windows Steam installation; use launch arguments if the client does not honour
  the tool. Native Steam is required on Linux. Flatpak Steam requires its own
  sandbox-compatible Pulsar extension and is rejected by this installer.

Compatibility mode follows the design in
[Pulsar PR #78](https://github.com/SpaceGT/Pulsar/pull/78), with a compiled launcher
instead of the experimental shell script. It recognises the exact Steam app ID,
preserves argument boundaries, skips Steam setup/graphics probes and disables
Pulsar's internal updater. Both launchers use the profiles beside the installation,
matching the configuration editor; no `-useHome` migration is imposed.

After compatibility installation, a prompt offers **Apply and restart Steam**.
Close games first. Accepting asks Steam to exit normally, waits for it to stop,
selects Pulsar automatically for the chosen game, and reopens Steam if it was
running. If Steam was already closed, settings are applied and you can start it
normally. Cancel leaves setup pending; **Home → Apply Steam setup** retries it.
There is no need to choose the compatibility tool manually in Steam.

Steam settings are edited only while Steam is closed, with backups and checks
for concurrent changes. Existing settings and comments are preserved. A
recognised launch wrapper for this Pulsar installation is removed from the
game's Launch Options, preserving trailing game arguments. Other launch wrappers
are kept; remove conflicting wrappers yourself. Steam-wide defaults and other
games are not changed. Backups use the `.pulsar.bak` suffix.

The default Pulsar folder is `%LOCALAPPDATA%\Pulsar` on Windows or
`$XDG_DATA_HOME/Pulsar` (normally `~/.local/share/Pulsar`) on Linux. A tool beside
an installed Pulsar defaults to it. `PULSAR_DATA_DIR` or `--target` overrides this.
Keep the tool outside that folder when installing/updating/uninstalling on Windows,
where running executables lock their directories.

The unified package includes both games' launchers. Game selection chooses the
shortcut and automatic Steam assignment; it does not select a different package.
Updates preserve the saved game and installation method. Use Update with another
selection to change them. An older receipt without a method defaults to launch
arguments. Install SE1 and SE2 against the same Pulsar folder if desired.

## Desktop navigation

The sidebar opens Home, Plugins, Profiles, Dev folders, Sources, Manage Pulsar and
Tool updates. The window resizes and scrolls; keyboard focus uses standard desktop
Tab navigation. Wizard choice cards fill the available content width, with centred
radio indicators; selected cards keep their cyan styling on hover in both themes.
**Light / dark** changes appearance and saves a Pulsar-only setting
beside the shared tool preferences. Magnetar's terminal theme is unaffected.

**Choose installation** lists detected and remembered installations, supports a
native folder picker and a bounded folder search, and accepts an optional
configuration override. The usual configuration locations are `<install>/Legacy`
for SE1 and `<install>/Modern` for SE2. Set an override when using `-useHome` or a
custom configuration location. Explicit CLI paths retain precedence.

**Start game** asks Steam to launch app 244850 (SE1) or 1133870 (SE2), retaining
Steam's launch configuration, overlay and controls. The selected installation
must match the installation configured in Steam.

## Plugins, development folders, sources and profiles

- **Plugins** lists cached hub/plugin catalogs, local manifests, local DLLs and
  development folders. Filter by name, ID or type; use Toggle selected, Space or
  double-click to change the active profile. Enabling a plugin includes cached
  dependencies. Missing dependencies are reported before saving. Pulsar refreshes
  remote catalogs on game launch.
- **Dev folders** registers a development source by selecting its XML manifest.
  Edit its name, folder, manifest, Enabled flag, active-profile selection and
  Debug build flag. Registration and selection in the active profile are separate.
  Folder renames update matching development IDs in saved profiles.
- **Sources** manages remote hubs, plugin repositories, local hubs and Workshop
  sources. Remote sources expose branch, manifest (where applicable), Enabled
  and Trusted. Location changes invalidate their cached hash/check time.
  Removing a source keeps its files and saved profile selections.
- **Profiles** saves the active plugin set, loads, updates, renames or deletes
  named presets. Loading/overwriting/deleting asks first. Version pins, debug
  flags and unknown XML fields are preserved. `Current` is reserved.

Changes save automatically through the existing configuration editor. Existing
files get `.bak` backups before their first change per session. Writes are atomic,
retain permissions and roll back multi-file operations on failure. Malformed XML
is reported without replacing it. Editing and setup share an operation lock and
require Pulsar and its game to be closed.

## Installation safety and recovery

Install/update verifies GitHub's SHA-256 digest and rejects unsafe package paths.
Compatibility mode resolves the current stable .NET 10 runtime from Microsoft's
release metadata and verifies the published SHA-512 before extracting it.
The runtime and launcher are staged before any installation is switched.
No distro package manager or system-wide runtime modification is involved.

The previous directory remains beside the target as
`.Pulsar-backup-TIMESTAMP-SUFFIX`. It includes the program and user data. Receipts
and shortcut backups are under `$XDG_STATE_HOME/pulsar-installer` on Linux and
`%LOCALAPPDATA%\CometWorks\config-tools\pulsar-installer` on Windows. A failed
switch restores the previous program, receipt, desktop entry and Steam registration.
Keep disk space for staging and backups; remove backups after checking the update.

Cancel task stops preparation and downloads. A switch already in progress finishes
or rolls back before the window closes. Setup refuses unrelated non-empty folders,
unsafe paths, concurrent operations and running installations.

Uninstall removes package-owned files for both games, this installation's shortcut,
and its compatibility registration/runtime where applicable. Profiles, local
plugins and user files remain; game installations and saves are never removed.
Compatibility mode offers the same Steam restart prompt to remove only mappings
that still point to this Pulsar installation, restoring the prior tool selection
when recorded. Other tools' mappings are preserved.
With launch arguments, remove the Pulsar wrapper and `%command%` manually while
keeping game arguments. Older LinuxCompat wrapper layouts require a new folder;
retain the old files and settings.

## Tool updates and prerequisites

Tool updates checks newer stable `pulsarconfig-vX.Y.Z` releases. Startup checks are
bounded to eight seconds and report availability without navigating away from
an open screen or installing anything. **Update and close** requires an explicit
choice, verifies the download and keeps the previous executable. Reopen the tool
after it closes. See [tool update recovery](../README.md#updating-the-tools).

**Check prerequisites** reports .NET 10, Steam and the selected game, plus .NET
Framework 4.8 on Windows or GPU/display/audio libraries on Linux. These checks are
advisory; host libraries can differ from those in Steam's container. Compatibility
mode includes .NET 10 but the game's other prerequisites still apply. Neither
X11/Wayland nor SDL input settings are forced for the game.

## Scripted and offline use

CLI actions work without opening Avalonia or requiring a display:

```sh
PulsarConfig install --target /path/to/Pulsar --integration launch-options --yes
PulsarConfig install --target /path/to/Pulsar --game se2 --integration compat-tool --steam-root /path/to/Steam --yes
PulsarConfig update --target /path/to/Pulsar --yes
PulsarConfig uninstall --target /path/to/Pulsar --yes
PulsarConfig apply-steam --target /path/to/Pulsar --yes
```

`apply-steam` requires Steam already closed; the CLI never restarts it. Run this
command after compatibility install/uninstall, then start Steam normally.
`--integration auto` (default) preserves the saved mode. Omitting `--game` keeps
the saved game. The same options work with Windows paths.

`--archive FILE` uses a trusted local Pulsar ZIP/tar.gz, optionally checked with
`--sha256 HEX`. Compatibility mode still downloads its private runtime, so use
launch arguments for fully offline installation. `--check-update`, `--self-update`,
`--tool-version` and `--help` remain available.

## Build and validation

```sh
dotnet test PulsarConfigTests/PulsarConfigTests.csproj -c Release
pwsh -File Scripts/publish.ps1 -Tool PulsarConfig -Rid linux-x64
```

The build embeds a platform-specific `PulsarCompat` launcher. Publishing still
produces one self-contained configuration-tool executable. Desktop tests use
Avalonia.Headless; installer, XML compatibility and self-update tests remain.
