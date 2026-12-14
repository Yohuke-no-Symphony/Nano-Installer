# Local validation / 本地验收记录

## 2026-12-14 · 布局 2 和工具套件发布

本轮在 macOS ARM64 上作 Debug 构建和定向验证。下表区分运行时模拟和 Windows 真实安装。协议 1 的历史测量仅作为基线。

| 对象 | 结果 |
| --- | --- |
| 编译器和 DSL | 65 项通过。含可选分支、不可达操作、控件可见性、草稿、窗口样式、产品示例与文件扫描 |
| Studio 与向导 | 75 项通过。含七种模板、缩略图、模板资源复制、显式升级和撤销、共享树编辑、拖动缩放、状态切换及模拟安装 |
| 布局协议 | 3 项通过。覆盖布局 1 兼容、布局 2 AOT 序列化元数据及拒绝旧运行模板 |
| 套件发布 | Pester 20 项通过。使用外部命令替身。PSScriptAnalyzer 未报告警告或错误 |
| AegiNext | WindowsInstaller Pester 35 项通过。使用发布替身验证工具发现与提前失败路径 |
| CLI | 创建七个模板并比对源文件。六个完整模板及 AegiNext 正式脚本通过临时载荷扫描。空白模板按预期返回工程诊断，退出码 3 |
| 桌面 | Avalonia Headless 复核欢迎页默认和最小窗口尺寸、三种语言、按钮操作和模拟安装流程。未启动实际安装事务 |

Rider 中选择 `NanoInstaller.Studio`，工作目录选解决方案根目录，运行参数为 `../aegi-next/scripts/publish/AegiNext.nsiw`。人工验收可切换语言和深浅色、尝试拖动底部按钮及删除介绍文字并撤销。新建工程时分别选择快速安装和空白画布，核对高级选项与草稿诊断。

本次没有执行发布或生成安装包。Windows 原生 AOT 发布、NSIS 编译、离线安装、UAC、升级回滚、卸载、签名及新版体积尚需实机验证。macOS DMG 流程也只做了模拟验证。详见[发布说明](release.md)。

## Historical baseline · protocol 1

2026-12-14 · macOS ARM64 · .NET SDK 10.0.404 · Avalonia 12.1.6 · protocol 1

## Automated checks

| Scope | Result |
|---|---|
| Locked restore and Release solution build | 0 warnings, 0 errors |
| Compiler and DSL | 48 passed |
| Installation engine and recovery | 32 passed |
| Packaging, PE resources and signing | 11 passed, test signature independently verified with OpenSSL |
| Studio and shared wizard | 44 passed in the updated Release build, no skips. Locked restore and Studio build passed with zero warnings and errors. |
| AegiNext Setup, Publish, Release, WindowsInstaller and Shortcut Pester suites | 131 passed, 5 Windows-only cases skipped |
| AegiNext PowerShell and real Nano CLI | Test PE shells, four simulated entries, real AegiNext project, icon, logo, version and full tag. Output inventory and ES256 sidecar verified |
| Studio / CLI parity | The headless Studio build command and Release CLI produced byte-identical unsigned test EXEs from one project and x64 test template |
| macOS ARM64 preview | Ad-hoc code signature and DMG checksum verified. Mounted read-only, launched Studio with the project, ran CLI validation, test packaging and test signature verification, then closed Studio and detached the volume |

The [design view](screenshots/studio-designer.png), [source view](screenshots/studio-source.png) and [wizard](screenshots/setup-options.png) were rendered using Avalonia Headless and Skia on macOS. Their system integration and DPI behavior still need a Windows pass.

## Studio workbench / 工作台复验

The Studio test project covers first-run storage on an empty profile, settings persistence, independent theme selection, project creation, recent projects, unsaved edits, dock restoration, tab moves, panel hiding, layout recovery, control placement and undo. The screenshots use the production Avalonia styles with headless Skia. Native title bar buttons are outside the headless checks.

在 macOS ARM64 的临时窗口中，向 AppKit 分派按下、拖动与释放事件，验证从控件箱插入 `Text` 后可以撤销到原文。合成拖动在进程内补充了左键按住标记。仍需使用物理鼠标复测，并在 Windows 上检查不同缩放比例下的标题栏按钮、停靠和拖放。

## Compression

The measurement used the actual existing Windows publish directories for both Danmu products. The CLI scanned each project and emitted a temporary package using an x64 PE test fixture for the host, wizard and uninstaller. Only the compressed product data is compared. NSIS compiled the same hash-checked files in a minimal solid LZMA script. The approximate NSIS payload subtracts the matching empty setup. The timer for Nano includes project scanning, PE processing, compression and full unpacked hash verification. The NSIS timer covers compilation. Timings are single local observations.

| Product | Files | Source bytes | Nano LZMA2 bytes | NSIS LZMA estimate | Nano time | NSIS time |
|---|---:|---:|---:|---:|---:|---:|
| Danmu Neo | 242 | 116,578,731 | 36,117,820 (30.98%) | 35,818,911 (30.73%) | 18.56 s | 21.28 s |
| Danmu Panel | 254 | 228,176,896 | 56,392,254 (24.71%) | 55,769,015 (24.44%) | 37.46 s | 43.86 s |

A separate Native AOT trimming probe successfully compiled all three entry points for the local macOS ARM64 toolchain. The raw bootstrap was 2,532,056 bytes. The local wizard plus its macOS native libraries compressed to 10,784,699 bytes, the uninstaller to 1,099,860 bytes, using the same 16 MiB LZMA2 blocks at level 5. Their sum was 13.75 MiB, excluding product resources, indexes and signatures. These macOS binaries were never used as Windows templates. Windows dependencies, PE resources, AOT linking and signing change the result. The Windows 20 MiB target remains unverified.

## Windows gate

使用受信任的 Windows 构建机生成模板，把模板、完整应用目录及测试工具离线转移到测试环境。先运行 [Windows 验收脚本和检查表](windows.md)，在普通用户和管理员环境中分别覆盖安装、NSIS 升级、Nano 再升级、文件占用、恢复、卸载与清理。验收时还需覆盖真实 AegiNext 旧包、签名和时间戳、无现代 .NET 的断网环境、原用户重启，以及 macOS 使用正式模板交叉打包。测试夹具和 Mac 预览版不具备正式分发资格。

Run from the AegiNext checkout with a real application tree and the full suite installed. Use fresh output directories for each publication. Each compression run uses and removes a unique temporary directory. The script compares a direct source-to-root mapping. `-EnforceBudget` fails if the actual overhead exceeds 20 MiB.

```powershell
pwsh -File ../nano-installer/scripts/measure.ps1 -Project ./scripts/publish/AegiNext.nsiw -Payload C:/Build/AegiNext -MakeNsis C:/Tools/NSIS/makensis.exe -EnforceBudget
pwsh -File ./release.ps1 -NanoInstallerPath 'C:/Tools/Nano Installer/cli/nano-installer.exe'
```

Use a tagged commit for the release check. Also build a portable application without `-CreateInstaller` and run the existing DMG acceptance flow on each Mac architecture. No Windows host, production signing credentials or complete AegiNext Windows payload were available during this run.
