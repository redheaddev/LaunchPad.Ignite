# LaunchPad.Ignite

LaunchPad.Ignite is a keyboard-driven command launcher built with .NET 8 and Avalonia. It provides a compact mini mode and a full launcher window for searching and running commands, managing command packs, and working with secrets.

## Features

- Search and run built-in and user-defined commands.
- Switch between main and mini launcher modes.
- Manage command packs and add-ons through the app.
- Store secrets and copy selected secret values to the clipboard with automatic expiration. The clipboard is cleared only if its contents have not changed; the countdown can be clicked to add 30 seconds.
- Optionally collect a session-only, text-only clipboard history with search, copy, and clear controls.
- Track command history and configure launcher settings.

## Install

Download the installer for your Windows architecture from the repository's Releases page:

- `LaunchPad.Ignite-Setup_<version>_win-x64.exe` for 64-bit x86 Windows.
- `LaunchPad.Ignite-Setup_<version>_win-arm64.exe` for ARM64 Windows.

Run the installer for a per-user installation. The installer can optionally create a desktop shortcut.

## Use

Launch the app and start typing to search available commands. **Enter** runs the typed line with its ghost text by default; change this under **Settings > General > Accept ghost text on Enter**. Hold **Shift** with a launch shortcut to use the opposite behavior. **Ctrl+Enter** opens a new window where supported, **Alt+Enter** runs as another user, and **Ctrl+Alt+Enter** runs elevated. **Shift+Enter** opens a selected file path in a terminal instead. Use **Tab** or **Right Arrow** to accept a completion, and **Esc** to close the launcher. The default activation shortcut is **Alt+Space**.

You can also type an executable path to launch it directly. Windows supports `.exe`, `.com`, `.bat`, and `.cmd` files, and resolves command names from `PATH`; macOS supports executable files and `.app` bundles, while Linux supports executable files.

Use the settings and help buttons in the main window for configuration and command guidance. Secret commands prompt for secret names and values as needed. Secret values are not included in command result messages. Avoid copying other sensitive content to the clipboard while a secret countdown is active, since expiration only clears the clipboard when it still contains the copied secret.

Enable clipboard history under **Settings > Clipboard**. Run `clipboard list` to show recent entries and their IDs, `clipboard copy <id>` to restore one to the clipboard, or `clipboard clear` to clear the session history after confirmation. History is off by default, held in memory only, and cleared when LaunchPad exits. LaunchPad's expiring secret copies are excluded; disable history before copying other sensitive content.

### Snippet arguments

Use `snippet set deploy` to open the editor. In **Arguments**, declare comma-separated environment variable names, for example `project, repo, orgUrl`. Avoid `name`, which identifies the snippet itself. Reference arguments in the script:

```powershell
Write-Output "Repository: $env:repo"
Write-Output "URL: $env:orgUrl/$env:project/_git/$env:repo"
```

For a shell snippet, use `$repo` or `${repo}` instead, matching the declared casing. LaunchPad variables are not expanded directly inside scripts; pass them as arguments:

```text
snippet run deploy project=architecture repo=Ignite orgUrl=$ado:orgUrl
snippet show deploy project="My Project" repo=Ignite orgUrl=$ado:orgUrl
```

Both commands prompt for omitted arguments. `run` starts the script in a terminal; `show` opens a text preview with argument references substituted and allowed-secret references redacted. Copy copies the displayed preview; it does not execute the script.

Optionally configure **Argument lists** in the editor:

```text
project=enum:ado:project, repo=@ado:repos(<project>)
```

For `run` and `show`, typing `project=` suggests project values. Enter `project=value` before `repo=` to load the dependent repository list. List sources provide suggestions; custom values are still accepted. The ADO extension must supply these lists.

## Build and test

Requirements: .NET 8 SDK and Visual Studio 2022 or later (or another supported .NET development environment).

```powershell
dotnet restore LaunchPad.Ignite.sln
dotnet build LaunchPad.Ignite.sln
dotnet test LaunchPad.Ignite.Tests/LaunchPad.Ignite.Tests.csproj
```

## Package all platforms

The `Package all platforms` GitHub Actions workflow builds packages on native runners for Windows x64 and ARM64, Linux x64 and ARM64, and macOS x64 by default. To build a macOS ARM64 package, run the workflow manually and select the ARM64 architecture. Manual runs create downloadable build artifacts without publishing a release. To publish a release, run `./scripts/release.ps1`; it increments the patch version, commits the version bump, creates a matching annotated tag, and pushes the current branch and tag to `origin`. Use `-Version 1.2.3` to choose a version explicitly or `-WhatIf` to preview the operation. The script requires a clean working tree. After all default platform builds succeed, the workflow creates a GitHub Release with generated notes and attaches the packages.

The macOS artifacts are ZIPs containing versioned `.app` bundles. The Linux artifacts are architecture-specific tarballs. Windows artifacts are per-user Inno Setup installers.

## Build platform packages locally

On Windows, install Inno Setup 6 or 7 and run the repository script from the root directory:

```powershell
./Installer/build-installer.ps1 -RuntimeIdentifier both
```

The script publishes and builds installers for `win-x64` and `win-arm64`, placing them in `Installer/artifacts`. It also copies the x64 installer to `C:\temp\LaunchPad.Ignite.Install`.

The installer release process expects the app version to be bumped before building. See `.github/copilot-instructions.md` for repository-specific packaging requirements.

## Build a Linux package

On Linux, build the portable x64 tarball (the default) with the .NET 8 SDK:

```bash
bash ./scripts/package-linux-app.sh
```

To build the ARM64 tarball, pass the project version and `linux-arm64` runtime identifier:

```bash
bash ./scripts/package-linux-app.sh "$(dotnet msbuild LaunchPad.Ignite.App/LaunchPad.Ignite.App.csproj -getProperty:Version -nologo)" linux-arm64
```

The architecture-specific archive is written to `LaunchPad.Ignite.App/artifacts/linux`. Extract it to a permanent location, open a terminal in the extracted directory, run `chmod +x ./LaunchPad.Ignite.App ./install-linux-app.sh`, then run `./install-linux-app.sh` and launch LaunchPad Ignite from the applications menu. The installer adds the lowercase desktop application ID `io.github.redheaddev.launchpadignite` so Wayland portals can associate global shortcut registration with the app; keep the extracted directory in place. Use the package matching the machine's CPU architecture (`linux-x64` or `linux-arm64`). A graphical desktop session is required. Global activation hotkeys use a keyboard hook in X11 sessions and the desktop's `org.freedesktop.portal.GlobalShortcuts` portal in Wayland sessions. Wayland support depends on the desktop portal implementation and may require approving the shortcut. On GNOME Wayland, saving a changed hotkey clears LaunchPad's saved portal shortcut preference before registering the new chord; other Wayland desktops use their portal configuration flow. Wayland shortcut diagnostics are written to `$XDG_STATE_HOME/LaunchPad.Ignite/activation-hotkey.log`, or `~/.local/state/LaunchPad.Ignite/activation-hotkey.log` if `XDG_STATE_HOME` is unset. Linux secret storage uses the desktop Secret Service (libsecret / the system keyring) when the `secret-tool` CLI is available; on headless or unsupported sessions, secret commands report that limitation and do not store values.

On macOS, build a ZIP containing the app bundle for the host architecture, or specify an architecture explicitly:

```bash
bash ./scripts/package-macos-app.sh
bash ./scripts/package-macos-app.sh 1.0.30 osx-arm64
```

## Project layout

- `LaunchPad.Ignite.App` — Avalonia desktop app and application services.
- `LaunchPad.Ignite.Core` — command parsing, execution, and shared domain types.
- `LaunchPad.Ignite.Tests` — automated tests.
- `Installer` — Inno Setup script and installer build script.
- `scripts` — platform-specific app packaging scripts.
