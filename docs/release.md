# 发布 Nano Installer 工具套件

脚本只在本机生成文件。提交、打标签、推送、公证和上传由发布者单独完成。下面的命令用于有权限的构建机。替身测试无需准备 Windows 或 macOS 发布工具。

## 选择入口

| 入口 | 默认产物 | 版本来源 |
|---|---|---|
| `release.ps1` | Windows 便携目录与 NSIS 安装包，或 macOS 应用与 DMG | 当前提交上的发布标签 |
| `publish.ps1` | 便携目录或应用，可选 `-CreateInstaller` 或 `-CreateDmg` | 默认 `Directory.Build.props` 的 `NanoBaseVersion` 加 `-dev`，指定标签后执行正式校验 |
| `scripts/publish.ps1` | 保留旧参数，按宿主选择安装包或 DMG | 同开发发布 |

使用 PowerShell 7.2 及以上版本、与 `global.json` 兼容的 .NET SDK、CMake 和项目要求的原生工具链。Windows 构建机须能发布 x64 Native AOT。生成套件安装器额外需要 NSIS 3.11 或以上版本，可通过 `-NsisPath` 指向 `makensis.exe`。Windows ARM64 宿主仍以 x64 为目标，须具备对应的 x64 工具链。macOS 使用本机架构、`codesign` 与 `hdiutil`。

正式发布默认写入 `artifacts/releases/<RID>/<UTC 时间>-<8 位 ID>/`，开发发布使用 `artifacts/publish/` 下的同类目录。`-OutputDirectory` 和别名 `-Output` 接受相对当前工作目录或绝对的**全新目录**。脚本先在同一父目录内暂存，校验通过后整体移入目标位置。发生错误时清理本次暂存目录，保留已有包和可复用的编译缓存。

## 正式发布

先在 Windows 上构建。下例假设完整仓库的 HEAD 已经存在相应的标签。

```powershell
pwsh -NoProfile -File ./release.ps1 -Tag rel/beta/1.2.3.4 -NsisPath 'C:\Program Files (x86)\NSIS\makensis.exe'
```

Windows 输出包含 `NanoInstaller/`、`NanoInstaller-1.2.3-beta.4-win-x64-setup.exe` 和 `package-manifest.json`。其中 `NanoInstaller/cli/nano-installer.exe` 与 Studio 共用 `NanoInstaller/templates/win-x64/`。NSIS 只封装工具套件自身，CLI 和 Studio 继续用 Nano Installer 模板生成产品安装包。

将 Windows 输出中的整个 `NanoInstaller/templates/win-x64/` 目录通过可信途径交给 Mac 构建机。两台构建机使用同一提交和同一发布标签。

```powershell
pwsh -NoProfile -File ./release.ps1 -Tag rel/beta/1.2.3.4 -Templates ./transfer/win-x64
```

Mac 输出包含 `Nano Installer Studio.app`、对应架构的 `NanoInstaller-1.2.3-beta.4-osx-arm64.dmg` 或 `…-osx-x64.dmg`，以及独立清单。默认 `-SigningIdentity '-'` 使用临时签名。公开分发前需单独准备正式签名、公证与验收。脚本不会下载证书或上传文件。

### Studio 界面语言

语言文件位于 `src/NanoInstaller.Studio/I18n/Languages/`。新增语言时复制 `en-US.json`，以区域标识符命名文件，更新 `LanguageID`、`LanguageName` 和 `Strings`，保留翻译键与格式占位符。Studio 启动时读取语言文件，缺少的翻译逐项回退到英语。工程标识符、源码和安装向导自身的语言由工程控制。

Windows 套件将文件放在 `NanoInstaller/i18n/`，macOS 放在 `Nano Installer Studio.app/Contents/MacOS/i18n/`。发布脚本在封装前检查英语、简体中文和日语是否齐全，并校验所有语言包的区域标识符、重复键、翻译键集合和占位符。语言文件随其余资源一起计入发布清单。

### 版本规则

- `rel/beta/x.y.z.n` 显示为 `x.y.z-beta.n`，`rel/stable/x.y.z.n` 显示为 `x.y.z`。每一段范围为 0 至 65534，禁止多余的前导零。
- 省略 `-Tag` 时，HEAD 上必须能唯一确定发布身份。`-Version x.y.z.n` 可校验或筛选身份。完整历史的 `git rev-list --count HEAD` 决定系统构建号，同一提交在各平台使用相同编号。
- `AssemblyVersion` 为 `x.y.z.0`，`FileVersion` 为 `x.y.z.<系统构建号>`。`Version` 与 `InformationalVersion` 使用产品显示版本。Mac 的 `CFBundleShortVersionString` 使用三段基础版本，`CFBundleVersion` 使用系统构建号。
- 尚未创建标签的测试包可显式使用 `-Tag rel/beta/1.2.3.99 -Force` 或 `--force`。该模式仍检查历史、版本和标签归属，拒绝指向其他提交的标签，且不会创建或移动标签。
- `package-manifest.json` 的 schema 1 记录标签、渠道、发布序号、系统构建号、Git SHA、工作区变更状态、测试包标志、平台、配置、模板协议、支持的布局版本和文件清单。清单自身不参与散列。每个交付文件记录相对路径、字节数和 SHA-256。散列可检查一致性，发布身份仍需独立信任来源。

### 复用编译缓存

`-SkipBuild` 复用 `artifacts/publish-cache/<RID>/<Configuration>/` 中相同版本、Git 快照、源码摘要及配置的自包含输出。脚本逐文件核对缓存，缺失、版本不符或摘要变化时会拒绝。复用后仍会验证模板、组装平台产物并写入新目录。`-Jobs` 控制 MSBuild 并行度，默认 2，范围 1 至 128。`-Configuration` 默认 `Release`。`-RuntimeIdentifier` 只能选择当前宿主对应的目标。`-NuGetSource` 可以提供本地包源。

## 开发与模板传递

```powershell
# Windows 生成开发模板，默认版本为 1.0.0-dev
pwsh -NoProfile -File ./publish.ps1 -TemplatesOnly -Output ./artifacts/transfer

# Windows 只发布便携目录，或附带套件安装器
pwsh -NoProfile -File ./publish.ps1
pwsh -NoProfile -File ./publish.ps1 -CreateInstaller -SkipBuild

# macOS 有匹配的 Windows 模板时生成完整 DMG
pwsh -NoProfile -File ./publish.ps1 -Templates ./artifacts/transfer/win-x64 -CreateDmg

# macOS 无模板时只提供预览功能，生成带 -preview 后缀的 DMG
pwsh -NoProfile -File ./publish.ps1 -Preview
```

如需单独传递正式模板，在 Windows 运行 `publish.ps1 -TemplatesOnly -Tag <发布标签>`。模板目录须保留 `Bootstrap.exe`、`Uninstall.exe`、`runtime/` 和 `template.json`。清单声明协议 2、产品显示版本及文件摘要，`capabilities` 必须包含 `expressions` 和 `uninstallActions`。更新 DSL 后须重新生成 CLI 和 Windows 模板，即使版本号相同也不能沿用旧模板。套件中的 CLI 通过 `--version --json` 报告版本、协议 2、布局版本 1 与 2 及 `templateReady`。预览包应报告模板不可用，完整包必须通过模板校验。开发版和正式版模板不能混用。

## Windows 安装与卸载

安装器使用 Unicode MUI2，提供简体中文、英语和日语。安装后可离线运行 Studio 和 CLI，目标机器无需安装现代 .NET SDK。安装和卸载阶段使用 Windows 自带的 64 位 Windows PowerShell 5.1。NSIS 把内嵌助手释放到独立插件临时目录，从 Windows 系统目录启动 PowerShell，使用 `-NoProfile` 与仅对该子进程生效的 `RemoteSigned`。不改系统执行策略。企业策略禁止运行脚本时应由管理员评估，安装不会绕过组策略。

| 参数 | 行为 |
|---|---|
| `/S` | 静默安装或卸载。成功返回 0，错误返回非零 |
| `/CurrentUser` | 默认范围。使用普通用户权限，首次默认 `%LOCALAPPDATA%\Programs\Nano Installer` |
| `/AllUsers` | 请求 UAC。目标固定为 64 位 Program Files 下的 `Nano Installer` |
| `/DesktopShortcut`、`/NoDesktopShortcut` | 开启或关闭桌面快捷方式 |
| `/AddToPath`、`/NoAddToPath` | 开启或关闭 CLI 目录加入相应用户或系统 PATH |
| `/D=C:\Apps\Nano Installer` | 自定义当前用户安装目录，按 NSIS 约定置于最后，不给值添加引号 |

首次安装选择空目录。升级复用已登记范围和目录，静默升级未明确指定的选项沿用上次选择。开始菜单始终提供 Studio 与卸载入口。安装清单保存在 `.nano-suite.json`，注册表保存清单摘要。升级首先校验登记、占用状态与已安装文件的哈希，遇到外部同名文件或用户修改过的待替换文件会终止。卸载只移除带有匹配摘要的清单文件和快捷方式，并保留未知文件及预先存在的 PATH 条目。操作中的可捕获错误会尝试回滚。停电或强制结束进程后的自动恢复尚未验证。

## 仅运行替身测试

在已安装 Pester 5.7.1 的 PowerShell 7 环境运行以下命令。

```powershell
Invoke-Pester -Path ./Tests/Release -Output Detailed
```

测试在 `TestDrive` 中放置占位文件，模拟宿主、Git、dotnet、NSIS、CLI、签名与磁盘映像工具的返回值。测试不编译 NSIS、不发布二进制、不调用签名服务。正式分发前另需在干净的 Windows x64 设备上检查实际 NSIS 编译、离线安装、双范围和 UAC、占用失败回滚、静默升级、修改文件保护、卸载与 PATH 归属，并在每种目标 Mac 上检查真实代码签名、挂载和启动。
