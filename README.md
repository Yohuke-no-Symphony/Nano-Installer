<p align="center"><img src="assets/NanoInstaller-256.png" width="116" alt="Debumori in an open beige installation box"></p>

# Nano Installer

[简体中文](README.zh-CN.md) · [DSL reference](docs/dsl.md) · [Signing and updates](docs/updates.md) · [Windows acceptance](docs/windows.md) · [Build measurements](docs/validation.md)

Nano Installer turns an application directory and a versioned `.nsiw` project into an offline Windows x64 setup. Edit the same project in Studio or in Git. The command-line tool and Studio use one compiler. A product can provide its own icon, pages, translations, components, shortcuts, registry entries and upgrade rules. The [Windows integration guide](docs/dsl.md#windows-integration) covers PATH, named variables, file and URL handlers, and bundled prerequisites.

**Release status** — The macOS preview includes Studio and the CLI. Building real Windows installers requires a locally provisioned Windows Native AOT template. Windows lifecycle acceptance and the 20 MiB overhead target are still open. Check [the validation record](docs/validation.md) before deploying.

![Dark Studio workspace with a light wizard preview](docs/screenshots/studio-designer.png)

[Welcome](docs/screenshots/studio-welcome.png) · [New project](docs/screenshots/studio-new-project.png) · [Settings](docs/screenshots/studio-settings.png) · [Source editor](docs/screenshots/studio-source.png) · [Wizard preview](docs/screenshots/setup-options.png)

## Studio workspace

Open a recent project from the welcome screen or choose **File → New project**. Enter the application name, ID, executable and project folder. Studio creates `<ID>.nsiw` and prompts for a different name if that file exists. Close the project to return home. The list stores up to 20 recent projects. Removing an entry leaves the file on disk.

- **File → Settings** controls interface language, appearance, default project folder, initial zoom and split view. **View → Studio theme** also switches between the system, light and dark themes.
- The designer theme selector affects the canvas and preview window only. **Use project theme** reads `Mode` in `[Theme]`. Edit the project theme to change the shipped wizard.
- Drag a panel header within the main window. Drop in the center to group tabs or at an edge to split a pane. Reopen hidden tools from **Window**. Studio remembers the layout. Choose **Window → Reset layout** to restore the defaults.
- Click a toolbox control to insert it or drag it onto the canvas. Press Esc to cancel a drag or undo the change after dropping. The toolbox adjusts its column count to the panel width.
- Search **Project** by identifier or control type. Right-click a row to add or remove items. Drag above or below a row to reorder, or onto a page or container to move a control and its children. Page sorting preserves explicit navigation. Run **Validate** after changing the page order to check the flow.
- Use the three designer buttons to snap to the parent’s edges and center, align with nearby controls, or snap to an 8-unit grid. The first two start enabled. Hold Alt (Option on macOS) to suspend snapping during a drag or resize.

Preferences, layout and recent projects are stored in `settings.json`, `workspace.json` and `recent-projects.json` under `NanoInstaller/Studio` in the local application data directory.

## Editing the installer window

**File → New project** offers Modern steps, Classic wizard, Brand panel, Single page, Quick install, Choose components and Blank canvas. Select a thumbnail and enter the product details. Layout 2 exposes the entire client area, including shared navigation, headings, artwork and actions. Select, move, reorder, hide or remove individual elements. Switch between Ready, Installing, Failed and Finished to edit state-specific controls. You can save a blank draft. Interactive preview and build require a valid installation flow.

- Opening an older project preserves its source. **Edit → Convert to editable layout** turns built-in content into explicit controls in a single undo step. Remove duplicate labels or branding in the control tree.
- **File → Save layout as template** stores the layout, theme, images and runtime choices in the local `NanoInstaller/Studio/templates` folder. Projects created from it get fresh product, payload, upgrade and signing settings and a separate `<ID>.assets` folder for images. Review any custom copy, tasks and labels before reusing them.
- To debug in Rider, select `NanoInstaller.Studio`, set the working directory to the solution root and pass `../aegi-next/scripts/publish/AegiNext.nsiw` as the program argument. With only this repository, use `templates/Default.nsiw`. The designer runs without a Windows runtime template or product payload. The screenshots above show an earlier release.

## Make an installer

Install the tools on the packaging machine. On Windows choose the PATH task if needed. On macOS copy Nano Installer Studio.app to Applications and put the following directory on PATH.

```sh
export PATH="/Applications/Nano Installer Studio.app/Contents/MacOS:$PATH"
```

Open [the default project](templates/Default.nsiw) in Studio or use the CLI. Put a self-contained application with `MyApp.exe` in a `payload` directory next to the new script. Preview simulates files, shortcuts, registry and PATH changes in memory and shows the results in the output panel. It uses the most recent validated inventory for this revision, or the required files, entry point and uninstaller before validation. Select **Validate** to check the real files and **Build** to choose an output directory.

```powershell
nano-installer --version --json
nano-installer init MyApp.nsiw --template Modern
nano-installer validate MyApp.nsiw
nano-installer build MyApp.nsiw --output ./releases
nano-installer inspect ./releases/MyApp-1.0.0-win-x64-setup.exe
nano-installer verify ./releases/MyApp-1.0.0-win-x64-setup.exe
```

`validate --syntax-only` skips disk scanning. `format` writes back the project. Commands accept `--json`. Exit codes are 0 for success, 1 for operating errors, 2 for usage, 3 for project diagnostics, 4 for invalid packages or signatures and 130 for cancellation. `--version` reports missing templates through `templateReady`. Package builds refuse to overwrite existing output. See [the signing contract](docs/updates.md) for `sign` and authenticated verification.

## Build the suite

Install Git, .NET SDK 10.0.403 or a newer patch in the same feature band, PowerShell 7.2+, CMake 3.20+ and a native compiler. Windows x64 requires Visual Studio with Desktop development with C++ and the Windows SDK. macOS requires Xcode Command Line Tools. The [LZMA SDK subset](native/README.md) is in this repository.

For local development, build the solution and launch Studio with the default project.

```powershell
dotnet restore NanoInstaller.sln --locked-mode
dotnet build NanoInstaller.sln -c Release --no-restore -m:1
dotnet run --project src/NanoInstaller.Studio -c Release --no-build -- templates/Default.nsiw
```

For packaging, run `install-dependency.ps1` once per build machine and configuration (default `Release`). It checks the installed tools and restores and audits the packages for the host, including Native AOT on Windows. Run it again after changing the SDK, project files or package settings, or clearing the dependency cache. Pass `-NuGetSource` to this script for a local feed. Both `publish.ps1` and `release.ps1` use `dotnet publish --no-restore`.

```powershell
pwsh -File ./install-dependency.ps1

# Windows development templates
pwsh -File ./publish.ps1 -TemplatesOnly -Output ./artifacts/transfer

# Windows release with a matching tag on HEAD
pwsh -File ./release.ps1 -Tag rel/beta/1.2.3.4
```

Only the Windows suite installer requires NSIS 3.11+. Pass `-NsisPath` for a custom location. For a macOS DMG, prepare dependencies on the Mac and pass `-Templates` with the matching Windows release templates. Use `publish.ps1` for development or the compatible `scripts/publish.ps1` entry. Releases derive their version from a `rel/stable/x.y.z.n` or `rel/beta/x.y.z.n` tag on HEAD. Use `-Tag` with `-Force` for an untagged test release. Each run produces a separate directory and a SHA-256 inventory in `package-manifest.json`. See the [release guide](docs/release.md). Public macOS distribution also requires Developer ID signing and notarization.

## Package layout

The Windows bootstrap and standalone uninstaller use Native AOT. The bootstrap first extracts the Avalonia wizard, native libraries and branding. The engine stages product files after confirmation. The package uses independent 16 MiB LZMA2 blocks, a bounded JSON index, per-file SHA-256 and a footer before the optional PE certificate table. Product files and the uninstaller have separate compression boundaries. The tooling measures overhead as the entire setup minus compressed application data.

The building blocks are in `src/`. Core holds the shared plan. Dsl and Compiler resolve the editable source and scan files. Packaging and Signing handle PE resources, compression and signatures. Engine and Platform.Windows own installation receipts, rollback, shortcuts and registry changes. Wizard is shared by Studio and Setup. Bootstrap, Setup and Uninstall form the Windows runtime.

## Product projects

- [AegiNext](examples/AegiNext.nsiw) requires the desktop app, export worker, CLI and MCP host. Its official script lives in the product repository under `scripts/publish/`. Use `publish.ps1 -CreateInstaller -Installer nano` for a GPLv3 page and optional PATH and project file integration.
- [Danmu Neo](examples/DanmuNeo.nsiw) and [Danmu Panel](examples/DanmuPanel.nsiw) are independent examples. Override `Payload` and `Icon` with absolute paths for an external checkout. Their release scripts are unchanged.
- [Nano Installer legacy sample](examples/NanoInstaller.nsiw) exercises layout 1 and the optional PATH task. NSIS installs the Windows tools.

The [project artwork](assets/NanoInstaller.Source.png) uses the supplied Debumori reference. [Image generation notes](assets/NanoInstaller.prompt.txt) and [icon export script](scripts/export-icons.ps1) are included. Product packages use their own branding.
