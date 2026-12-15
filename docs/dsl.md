# Nano Installer project format

[简体中文](dsl.zh-CN.md) · [Default project](../templates/Default.nsiw) · [Product examples](../examples/)

A `.nsiw` file describes one Windows x64 product. Studio and the CLI use the same parser, validator and package builder. The format is declarative. It has no shell, arbitrary scripts, plug-ins or dynamic code loading.

## First project

Save the following as `Editor.nsiw`. The source directory must contain `Editor.exe` and `tools/editor-cli.exe`. To let the user opt out of adding the command-line tools to PATH, include the checkbox shown under [Wizard](#wizard).

```ini
[Variables]
Payload=build:path:payload
ProductVersion=build:string:1.2.3
AddTools=runtime:bool:true

[Setup]
Id=Acme.Editor
Name=Acme Editor
Publisher=Acme
Version=${ProductVersion}
FileVersion=1.2.3.47
EntryPoint=Editor.exe

[Files.App]
Source=${Payload}
Include=**/*
Exclude=**/*.pdb
Required=Editor.exe,tools/editor-cli.exe

[Environment.Tools]
Type=AddToPath
Target=tools
Condition=AddTools && Scope == 'CurrentUser'

[Output]
FileName=Acme-${ProductVersion}-setup.exe
```

```powershell
nano-installer validate Editor.nsiw --syntax-only --json
nano-installer validate Editor.nsiw --define "Payload=C:\Build Output\Editor"
nano-installer build Editor.nsiw --define "Payload=C:\Build Output\Editor" --output .\out
nano-installer verify .\out\Acme-1.2.3-setup.exe
```

`--syntax-only` checks structure, references and value types without reading the payload. Full validation also checks files, targets and brand resources. Use `--json` for machine-readable diagnostics with one-based line and column numbers. A project error returns exit code 3. `nano-installer format Editor.nsiw` rewrites the project in place, retaining comments and section order. Studio edits an individual value without reformatting unrelated lines.

## Syntax and variables

- Use UTF-8. Write one `Key=Value` per line. Sections, keys and IDs are case-insensitive. Keep the documented spelling of enumerated values. A singleton uses `[Setup]`. A repeated item uses a unique name such as `[Files.App]`. Duplicate keys and duplicate section IDs are errors.
- Start a comment with `;` or a full-line `#`. Use double quotes around values containing semicolons or significant outer whitespace. Double a literal quotation mark. Windows backslashes need no escaping. A color such as `#3459D7` remains a value after `=`.
- Declare `Name=build:type:default` or `Name=runtime:type:default` in `[Variables]`. Plain `Name=value` means a build-time string. Types are `string`, `path`, `bool` and signed 32-bit `int`. Boolean literals are `true` and `false`. Build-time references use `${Name}`. Repeated `--define Name=Value` arguments override defaults. Defaults may reference other build variables. Undefined names and cycles stop compilation.
- Use runtime names directly in a binding or condition. The built-in condition values are `Scope`, `Directory`, `Language`, `LaunchApplication`, `Task.DesktopShortcut`, `Task.StartMenuShortcut`, `Component.Id` and `Task.Id`. Scope values are `CurrentUser` and `AllUsers`. The expression language supports quoted strings, booleans, integers, `!`, `&&`, `||`, parentheses, case-insensitive `==` and `!=`, and integer `<`, `<=`, `>` and `>=`. All references are checked, including both sides of boolean operators.

## Runtime expressions

Use `${Name}` for build variables and `{{expression}}` for runtime text. Supported fields are window `Title`, page `Title`, `StepTitle`, `Description`, `Text` and control `Text`, including all localized variants. The wizard selects the translation first. Write `{{{{` and `}}}}` to display literal `{{` and `}}`. Substituted user input is never parsed again.

In layout 2, keep `[Pages.Summary]` with `Type=Summary`. Each review value is an editable control. The composite `Type=Summary` control has been removed. See `SummaryArea` in the [default template](../templates/Default.nsiw).

```ini
[Computed]
IsMachine=Scope == 'AllUsers'
DataPath=path(System.AppData, Product.Id)
Shortcuts=join(' · ', if(Task.DesktopShortcut, 'Desktop', ''), if(Task.StartMenuShortcut, 'Start menu', ''))

[Controls.ReviewScope]
Type=Text
Page=Summary
Parent=SummaryArea
Text={{Product.Name}} {{Product.Version}}
Text.zh-CN={{Product.Name}} {{Product.Version}} · {{if(Computed.IsMachine, '所有用户', '仅当前用户')}}

[Controls.ReviewSpace]
Type=Text
Page=Summary
Parent=SummaryArea
Condition=Disk.HasAvailable
Text={{Install.Drive}} {{formatBytes(Disk.AvailableBytes)}}
```

- Define read-only values in `[Computed]` and refer to them as `Computed.Id` in expressions, conditions or a layout 2 text binding. Input controls and `Toggle` require writable bindings. Computed values, components and tasks allow forward references. Cycles and dependency chains over 64 levels are rejected. A hidden choice evaluates to false and remembers its previous selection when shown again.
- Write expressions directly in `Condition` and `[Computed]`. Use `if(condition, yes, no)` with a Boolean condition and two branches of the same type. The compiler checks every branch and translation. Runtime evaluation takes only the selected branch and short-circuits `&&` and `||`. Quote strings with single quotes and double an embedded quote.
- `path(base, segment, ...)` joins display paths using Windows separators. `join(separator, text, ...)` skips empty strings. `formatBytes(integer)` displays bytes in binary units. These functions perform no file operations.
- Product values are `Product.Id`, `Product.Name`, `Product.Version` and `Product.Publisher`. Action, file and choice conditions can use these values, runtime variables, `Scope`, `Directory`, `Language`, launch settings and effective tasks and components.
- Wizard-only values include `Install.DefaultDirectory`, `Install.Drive`, `Install.IsUpgrade`, `System.AppData`, `System.LocalAppData`, `System.ProgramFiles`, `Selection.Components` and `Selection.Tasks`. The latter two contain localized names of effective selections.
- `Disk.RequiredBytes` gives the full package staging size and `Disk.AvailableBytes` gives free space on the destination drive. Guard their rows with `Disk.HasRequired` and `Disk.HasAvailable`. Studio simulates Windows directories and free space. It uses simulated requirements until a successful scan supplies actual file sizes. Disk values are also limited to the wizard.

## Product and files

| Section | Fields and behavior |
| --- | --- |
| `[Setup]` | Required `Id`, `Name`, `Version` and `EntryPoint`. Keep the product ID stable across upgrades. The entry point is a relative packaged `.exe`. `Publisher` and `DirectoryName` default to the name. `Architecture` is `win-x64`. `Icon` is a build-time `.ico` path. |
| `[Setup]` version | Use `x.y.z` or `x.y.z-prerelease`. `FileVersion` is `x.y.z.build`, with components from 0 to 65534. The default build number is zero. Optional `Tag` identifies signed releases. An AegiNext tag such as `rel/beta/1.2.3.4` requires `Version=1.2.3-beta.4`. Its release sequence is independent of the Windows build number. |
| `[Setup]` defaults | `Scope=CurrentUser`, `DesktopShortcut=false`, `StartMenuShortcut=true`, `LaunchApplication=true`. Existing installations retain the discovered scope and directory. |
| `[Files.Id]` | `Source` is a file or directory relative to the project, or an absolute build path. `Target` is an installation subdirectory, default `.`. Files retain their relative names. `Include`, `Exclude` and `Required` are comma-separated globs against source-relative paths. Exclusions win. Every required pattern must match at least one selected file. `KeepEmptyDirectories=true` includes empty source subdirectories. |
| `[Directories.Id]` | `Path` creates an explicit relative directory, including an empty one. |
| `[Components.Id]` and `[Tasks.Id]` | `Name`, `Selected`, `Required` and `Condition`. Required choices cannot be unchecked. A file, directory, shortcut, registry entry or action can have both `Component=Id` and a `Condition`. When both are present both must hold. |

`*` matches within a path segment, `?` matches one character and `**` spans directories. `**/*.json` also includes files at the root. The compiler rejects parent traversal, Windows device names, conflicting paths including case-only differences, and symbolic links or junctions inside the selected source. The root names `Uninstall.exe`, `install-state.ini`, `.nano-install.json` and `.nano-transaction` belong to the installer.

## Wizard

### Layout 2

Run `nano-installer init App.nsiw --template Modern`. Also available are `Classic`, `Brand`, `Minimal`, `Quick`, `Components` and `Blank`. See [five steps](../templates/Default.nsiw), [inline installation](../templates/layouts/Minimal.nsiw), [collapsible options](../templates/layouts/Quick.nsiw) and [the AegiNext example](../examples/AegiNext.nsiw). Blank is a draft. Add installation, cancellation, recovery and completion actions before validation.

| Section | Contract |
| --- | --- |
| `[Window]` | `Width`, `Height`, `MinWidth` and `MinHeight` are device-independent pixels. Set `CanResize`, localized `Title` and an image `Icon`. The PE icon still comes from `Setup.Icon`. |
| `[Layout]` | Set `Version=2`, `Root` to the shared root ID and `StartPage` to the first unconditional interactive page in `Order`. Only declared elements appear. |
| `[Pages.Id]` | Use `Type=Custom` or a legacy page type listed below. Localize `Title`, `StepTitle`, `Text` and `Description`. Optional `Next` selects a forward destination. Navigation skips pages whose `Condition` is false. |
| `[Controls.Id]` | Set `Scope=Shared` for the shared tree with exactly one `PageHost`. Use one page ID or a comma-separated list in `OnPage`. For example, `OnPage=Welcome,Options` limits a shared subtree to those two pages. Leave it empty or omit it to allow all pages. For local content use `Page=Welcome`. `Parent` references a container in the same scope. |
| `[Styles.Id]` | Use `Style=Id`. Local values override dimensions, alignment, margins, padding, spacing, font, text alignment, stretch, background, foreground, border brush and thickness, corner radius and opacity. Colors accept `#RRGGBB` or `#AARRGGBB`. |

Use `Grid`, `StackPanel`, `Border`, `Canvas`, `WrapPanel`, `DockPanel` or `ScrollViewer`. Grid tracks support `Rows=Auto,*,48` and `Columns=2*,*`. Set `Row`, `Column`, `RowSpan`, `ColumnSpan`, canvas `X` and `Y` or `Dock` as appropriate. `Visible=false` hides a subtree and `Locked=true` protects it from visual edits. Visibility also requires the `Condition` and comma-separated `State` filter to match.

General controls include `Image`, `Text`, `Button`, `RadioButton`, `CheckBox`, `TextBox`, `ComboBox`, `Icon`, `Separator`, `Spacer` and `ProgressBar`. Text bindings include `ProductName`, `Version`, `Publisher`, `PageTitle`, `PageDescription`, `PageText`, `Directory`, `Operation`, `Status`, `Error` and runtime variables. Bind images to `Logo` or `Banner` or set `Source`. Installer controls include `DirectoryPicker`, `ScopeSelector`, `ComponentList`, `TaskList`, `ShortcutOptions`, `StepList`, `LanguageSelector`, `StatusText`, `ErrorText`, `LicenseViewer` and `DiskSpace`.

- In `Ready`, button actions include `Next`, `Back`, `GoTo` with `Target`, `Browse`, `Toggle` bound to a runtime bool, `Install` and `Cancel`. Navigation cannot bypass a license page. Include a `LicenseViewer` there.
- On a layout 2 `Type=License` page, set `LicenseFile=../../LICENSE`. Optionally add localized sources such as `LicenseFile.ja-JP`. Use a nonempty UTF-8 document up to 4 MiB. The package embeds it as literal text. Choose either a file or inline agreement text. A change to the displayed agreement requires fresh consent.
- Provide `Cancel` while `Installing`, `ErrorText`, `Retry` and `Cancel` when `Failed`, and `Finish` when `Finished`. Required actions must remain reachable without dynamic conditions. Optional `Progress` and `Finish` pages host progress and errors or completion. Otherwise the initiating page switches states in place.
- Drafts can have incomplete flows. Interactive preview, `validate` including `--syntax-only`, and `build` check navigation.

### Layout 1 compatibility

Projects without `[Layout]` use the following built-in wizard. Open them unchanged or choose **Edit → Convert to editable layout** to expand the implicit content in one undoable edit, preserving original controls, comments and translations.

```ini
[Pages.Options]
Type=Options
Order=20
Title=Installation options
Title.zh-CN=安装选项
Title.ja-JP=インストール設定

[Controls.Tools]
Type=CheckBox
Page=Options
Text=Add CLI tools to PATH
Text.zh-CN=将命令行工具添加到 PATH
Text.ja-JP=コマンドラインツールを PATH に追加
Binding=AddTools
Condition=Scope == 'CurrentUser'
Width=360
Height=38
X=0
Y=0
```

- `[Languages]` accepts a comma-separated `Supported` subset of `en-US,zh-CN,ja-JP`. Optional `Default` picks a supported locale. Without it, the wizard follows the system language and then the first listed locale. Add a locale suffix to a page's `Title`, `Description` or `Text`, a control's `Text`, or a component or task's `Name`. Keep an unqualified fallback.
- `[Theme]` accepts `Mode=Light|Dark`, `Accent`, `Background` and `Foreground` in `#RRGGBB`, plus `Logo` and `Banner` paths. Image files can be PNG, JPEG, WebP or BMP. The builder embeds them under `branding/`.
- `[Pages.Id]` has `Type`, `Title`, `Description`, `Text`, `Order` and `Condition`. Page types are `Welcome`, `License`, `Options`, `Summary`, `Progress` and `Finish`. The built-in five-step flow adds missing standard pages. Summary, progress and completion stay visible.
- `[Controls.Id]` requires `Page` and `Type`. Containers are `Grid`, `StackPanel` and `Border`. Other controls are `Image`, `Text`, `Button`, `RadioButton`, `CheckBox`, `TextBox`, `DirectoryPicker`, `ProgressBar` and `ComponentList`. `Parent` must be a container on the same page. Controls extend the built-in page.
- Set `Order`, `X`, `Y`, `Width`, `Height`, `Margin`, `HorizontalAlignment`, `VerticalAlignment` and `Orientation`. Use nonnegative integer coordinates, positive sizes, and one, two or four comma-separated margin integers. `Group`, `Checked`, `Source`, `Text` and `Condition` apply to the corresponding controls. Button `Action` values are `Next`, `Back`, `Cancel`, `Browse`, `Install` and `Finish`.
- `Binding` can refer to `Directory`, `AllUsers`, `DesktopShortcut`, `StartMenuShortcut`, `LaunchApplication`, `Task.Id`, `Component.Id` or a declared runtime variable.

## Operations and output

| Section | Fields and behavior |
| --- | --- |
| `[Shortcuts.Id]` | `Location=Desktop` or `Location=StartMenu`, a relative `Name` without `.lnk`, `Target` and optional `Arguments`. The target must belong to this package, including `Uninstall.exe`. Explicit shortcuts replace the generated set. Use `WorkingDirectory` for a packaged folder, `.` for the installation root, or omit it for the target's parent. `Icon` accepts a packaged ICO, EXE or DLL. `IconIndex` is a nonnegative integer and defaults to 0. |
| `[Environment.Id]` | `Type=AddToPath` adds the packaged `Target` directory to PATH in the selected scope, defaulting to the install root. The full directory path cannot contain `;` or `%`. IDs share a namespace with `Actions`. Use `Condition=Task.AddToPath` with a matching task for `/AddToPath` and `/NoAddToPath`. |
| `[FileAssociations.Id]` | `Extension=.project` adds the packaged `Target` EXE (default entry point) to Open with and preserves the user's default. The installation folder and handler path cannot contain `%`. `Name`, `Icon` and `IconIndex` are optional. Environment entries and both kinds of handler support `Condition` and `Component`. |
| `[UrlProtocols.Id]` | Specify a custom `Scheme` without the colon. Use the same `Target`, `Name`, `Icon` and `IconIndex` as for file associations. |
| `[Prerequisites.Id]` | `Source` points to an offline EXE or MSI. `Name` is optional. Detection runs in declaration order, independent of components and tasks. |
| `[Registry.Id]` | `Key=Software\Vendor\Product`, `Name`, `Type=String` or `Type=DWord` and `Value`. Scope selects HKCU or HKLM. The uninstall registration is managed separately. Registry values and shortcut arguments support `{app}` and `{scope}`. |
| `[Actions.Id]` | `Type=AddToPath` adds a packaged directory from `Target`, default `.`. `Type=Launch` selects a packaged executable, default entry point, with optional `Arguments` for the finish page. |
| `[Upgrade]` | `Legacy=None` or `Legacy=NSIS`, `RegistryId` for the existing uninstall key and `AllowDowngrade=false`. Enable migration only for a matching product. |
| `[Uninstall]` | `Name` and `CreateShortcut` customize the default Start menu uninstall link. Localize `CleanupText` for `[UninstallActions.Id]`. |
| `[Output]` | `FileName` is a single `.exe` filename. `CompressionLevel` ranges from 0 to 9 and defaults to 5. |
| `[Signing]` | Optional `Thumbprint` is a 40-digit certificate identifier. Set an RFC 3161 `TimestampUrl` with it. Fallbacks are `NANO_SIGN_THUMBPRINT` and `NANO_TIMESTAMP_URL`. `KeyEnvironment` names the environment variable pointing to a P-256 private PEM outside the payload. The default is `NANO_SIGN_KEY`. Detached signing requires a `Tag` and produces `.sig.json` alongside the installer. |

The [AegiNext example](../examples/AegiNext.nsiw) reads artwork and the GPLv3 agreement from a sibling `aegi-next` checkout. Override `Payload`, `Icon`, `Logo` and `License` with `--define` as needed. [Danmu Neo](../examples/DanmuNeo.nsiw) and [Danmu Panel](../examples/DanmuPanel.nsiw) assume the corresponding product's `Packaging/Windows` folder. [Nano Installer](../examples/NanoInstaller.nsiw) shows an optional PATH task.

## Windows integration

This fragment assumes a packaged `Demo.exe` and a separate `redist/runtime.exe` on the build machine. Selecting the task or passing `/Task=Tools` enables the variable and handler. The prerequisite runs its own detection.

```ini
[Environment.Home]
Type=SetVariable
Name=DEMO_HOME
Value={app}
Condition=Task.Tools

[UrlProtocols.Project]
Scheme=demo-project
Name=Demo Project
Target=Demo.exe
Condition=Task.Tools

[Tasks.Tools]
Name=Enable project integration
Selected=false

[Prerequisites.Runtime]
Name=Example Runtime
Source=redist/runtime.exe
Arguments=/quiet /norestart
RequireAdmin=true
DetectHive=HKLM
DetectKey=Software\Example\Runtime
DetectValue=Version
MinVersion=2.4.0
```

### Named environment variables and upgrades

`Type=SetVariable` follows the installation scope. Names start with an ASCII letter or underscore and may also contain digits. Use `AddToPath` for PATH. A single-line `Value` supports `{app}` and `{scope}`. Nano writes a literal string and leaves `%NAME%` unexpanded. Keep secrets out of the project, variable declarations and command arguments.

- On first selection, a matching value stays unowned. Interactive setup asks before replacing a different value and defaults to keeping it. `/S` and `--upgrade` default to `/OnConflict=Keep`. Use `/OnConflict=Overwrite` to save and replace the original value and type, or `/OnConflict=Fail` to abort on conflict.
- Upgrades update only unchanged values owned by this product. They preserve edits, deletions and previously unowned values. Deselecting the task or uninstalling restores an unchanged variable to its original state, deleting it if previously absent. The conflict policy applies to the current invocation only.

### URL protocols

Use 2–255 characters for `Scheme`. Start with an ASCII letter and continue with ASCII letters, digits, `+`, `-` or `.`. A trailing dot is invalid. Setup registers lowercase names and refuses reserved names and existing handlers. The command is fixed to `"application path" "%1"`. The receiving application must validate incoming URIs and arguments. Only declare protocols the application can parse.

### Offline prerequisites

Each installer occupies a separate compressed section. Keep installers outside `[Files]` sources to avoid packaging them twice. Studio lists prerequisites during preview without running them. The `inspect` and `build` JSON report compressed size as `prerequisiteBytes`.

- Omitting detection runs the prerequisite on every installation and upgrade. `DetectKey` is a relative key under `Software\`. `DetectHive` defaults to `HKLM` and also accepts `HKCU`. Both use the 64-bit registry view. A key alone checks for existence. `DetectValue` checks for a named value. `MinVersion` compares a string value as two to four numeric parts with missing parts padded with zero. A satisfied check skips execution.
- EXE installers receive only the packaged `Arguments`. Use the vendor's unattended options. MSI runs through system `msiexec.exe /i <file> /qn /norestart` with no additional arguments. `RequireAdmin` defaults to false. Enabling it requests elevation when needed even during per-user setup. The elevated process reopens the package and extracts and verifies the declared item.
- Exit codes 0 and 3010 permit setup to continue. Successful product installation returns 3010 if any prerequisite requested a restart. Nano never initiates a restart. Other codes and denied elevation stop setup before product installation. Cancellation waits for a running installer to exit. Rollback and uninstall leave shared prerequisites installed.

## Optional uninstall cleanup

```ini
[Uninstall]
CleanupText=Permanently delete my settings and personal library
CleanupText.zh-CN=永久删除我的设置和个人库
CleanupText.ja-JP=自分の設定と個人ライブラリを完全に削除する

[UninstallActions.UserData]
Type=RemoveDirectory
Root=ProductAppData
Target=.
Condition=Uninstall.Cleanup
```

`ProductAppData` resolves to the initiating user's `%APPDATA%\<Setup.Id>`. **`Target=.` permanently removes the whole product directory, including user-created files.** Use a fixed relative subdirectory such as `cache\preview` to narrow the scope. Absolute paths, parent traversal, wildcards, runtime substitutions and reparse points are rejected. The confirmation dialog lists the actual paths. Explain what data will be lost in `CleanupText`.

Installation evaluates the conditions with effective choices and hypothetical consent to select eligible actions for the hashed receipt. All eligible actions share one initially unchecked checkbox. The original, unelevated process performs cleanup only after explicit consent and successful removal of the last installation, with no pending installation to recover. Silent uninstall, upgrades, recovery, cancellation, direct elevation and removal failures preserve data. Cleanup failures produce a separate warning.

Rebuild the CLI and Windows templates together. Layout and protocol remain at 2. Template manifests must declare `expressions`, `uninstallActions`, `windowsIntegration`, `licenseFiles`, `environmentVariables`, `urlProtocols` and `prerequisites`.
