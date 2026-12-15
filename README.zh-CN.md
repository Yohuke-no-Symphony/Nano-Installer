<p align="center"><img src="assets/NanoInstaller-256.png" width="116" alt="Debumori 从米色安装盒里探出头"></p>

# Nano Installer

[English](README.md) · [DSL 参考](docs/dsl.zh-CN.md) · [签名与更新协议](docs/updates.md) · [Windows 验收](docs/windows.md) · [测量记录](docs/validation.md)

Nano Installer 把应用发布目录和一份 `.nsiw` 项目编译为 Windows x64 离线安装包。Studio 可以编辑配置、拖拽控件、预览向导和修改源码，CLI 用同一套编译器执行自动化构建。产品自行配置图标、页面、语言、组件、快捷方式、注册表和升级规则。可选的 [Windows 集成](docs/dsl.zh-CN.md#windows-集成) 支持 PATH、命名环境变量、文件关联、URL 协议和离线前置依赖。

**当前状态**　macOS 预览版包含 Studio 和 CLI。制作可安装的 Windows 包还需从 Windows 构建机导入本地 Native AOT 模板。Windows 实机验收和额外开销 20 MiB 的目标仍待验证，详见[测量记录](docs/validation.md)。

![深色工作台和浅色安装向导](docs/screenshots/studio-designer.png)

[欢迎页](docs/screenshots/studio-welcome.png) · [新建工程](docs/screenshots/studio-new-project.png) · [设置](docs/screenshots/studio-settings.png) · [源码视图](docs/screenshots/studio-source.png) · [安装向导预览](docs/screenshots/setup-options.png)

## Studio 工作台

从欢迎页打开最近工程，或用「文件 → 新建工程」指定应用名称、ID、入口程序和工程目录。Studio 会在选定目录中创建 `<ID>.nsiw`，遇到同名文件会提示改名。关闭工程后回到欢迎页。最近列表最多保留 20 条，移除记录会保留磁盘上的文件。

- 在「文件 → 设置」中修改界面语言、主题、默认工程目录、初始缩放和分栏。也可在「视图 → 工作台主题」中选择跟随系统、浅色或深色。
- 设计视图的主题选择器只影响画布和预览窗口。「跟随工程」使用脚本中 `[Theme]` 的 `Mode`。要改变发布给用户的外观，请修改工程主题。
- 在主窗口内拖动面板标题，放到中心合并为标签页，放到边缘横向或纵向拆分。关闭辅助面板后可从「窗口」菜单重新打开。Studio 自动保存布局，选择「窗口 → 恢复默认布局」可重置。
- 从控件箱单击添加，或将控件拖到画布上定位。拖动过程中按 Esc 可取消，松开后可撤销。控件箱会随面板宽度调整列数。
- 在「项目结构」中按标识符或控件类型搜索，右键单击节点可添加或删除项目。拖到行的上沿或下沿可排序，拖到页面或容器中可连同子控件一起移动。页面排序会保留显式导航配置，调整后可点击「校验」检查跳转关系。
- 设计器的三个吸附按钮分别控制容器边缘和中线、其他控件、8 单位网格。前两项默认开启。拖动或调整大小时，按住 Alt 键（macOS 上的 Option 键）可暂时关闭吸附。

Studio 在系统本地应用数据目录的 `NanoInstaller/Studio` 文件夹中保存 `settings.json`、`workspace.json` 和 `recent-projects.json`，分别用于设置、工作台布局和工程记录。

## 编辑安装界面

「文件 → 新建工程」提供现代分步、经典向导、品牌侧栏、极简单页、快速安装、组件选择和空白画布。选择缩略图后填写产品信息。新工程用布局 2 描述整个客户区。侧栏、步骤、标题、图片与操作按钮都是可以选中、拖动、重新排列、隐藏或删除的控件。共享容器管理多页复用的内容。设计器可以切换就绪、安装中、失败和完成四种状态。空白模板可以直接保存，完整预览与构建要求安装流程通过校验。

- 打开旧工程不会改写文件。「编辑 → 转换为可编辑界面」会将内置界面具体化，整次修改可一次撤销。转换后可在控件树删除多余的版本号或品牌区域。
- 「文件 → 将界面另存为模板」会把布局、主题、图像和运行时选项保存到本地的 `NanoInstaller/Studio/templates`。新工程使用独立的产品、文件、升级和签名配置。图片复制到工程旁的 `<ID>.assets`。自定义介绍、任务和控件文本会保留，复用前请检查。
- Rider 选择 `NanoInstaller.Studio`，工作目录选解决方案根目录，以 `../aegi-next/scripts/publish/AegiNext.nsiw` 作为程序参数即可预览正式配置。只有 Nano 仓库时可打开 `templates/Default.nsiw`。调试设计器无需 Windows 模板或真实载荷。上方旧版截图仅供参考。

## 制作安装包

在打包机上安装工具套件。Windows 安装时可勾选加入 PATH。macOS 把 Nano Installer Studio.app 拖到「应用程序」，在终端配置 CLI 目录。

```sh
export PATH="/Applications/Nano Installer Studio.app/Contents/MacOS:$PATH"
```

用 Studio 打开[默认项目](templates/Default.nsiw)，或者通过 CLI 新建。在脚本旁边创建 `payload` 目录，放入包含 `MyApp.exe` 的完整自包含应用。预览在内存中模拟安装，并在输出栏显示文件、快捷方式、注册表和 PATH 变更。校验后可复用同一修订的完整清单，未校验时只模拟必需文件、主程序和卸载器。点击「校验」检查实际文件，点击「构建」选择输出目录。

```powershell
nano-installer --version --json
nano-installer init MyApp.nsiw --template Modern
nano-installer validate MyApp.nsiw
nano-installer build MyApp.nsiw --output ./releases
nano-installer inspect ./releases/MyApp-1.0.0-win-x64-setup.exe
nano-installer verify ./releases/MyApp-1.0.0-win-x64-setup.exe
```

`validate --syntax-only` 跳过文件扫描，`format` 格式化并写回。命令支持 `--json`。退出码 0 表示成功，1 表示运行错误，2 表示参数错误，3 表示工程诊断，4 表示格式或验签失败，130 表示取消。`--version` 用 `templateReady` 报告模板是否可用。构建不会覆盖已有的同名产物。签名及可信发布身份校验见[协议文档](docs/updates.md)。

## 从源码构建套件

准备 Git、.NET SDK 10.0.403 或同一功能带的更高补丁版本、PowerShell 7.2+、CMake 3.20+ 和本机编译器。Windows x64 需要 Visual Studio 的 C++ 桌面开发工作负载及 Windows SDK，macOS 需要 Xcode Command Line Tools。工程已包含 [LZMA SDK 子集](native/README.md)。

本地开发时，可构建解决方案并用 Studio 打开默认项目。

```powershell
dotnet restore NanoInstaller.sln --locked-mode
dotnet build NanoInstaller.sln -c Release --no-restore -m:1
dotnet run --project src/NanoInstaller.Studio -c Release --no-build -- templates/Default.nsiw
```

打包前，每台构建机按配置分别运行一次 `install-dependency.ps1`，默认配置为 `Release`。脚本检查已安装的工具，还原并审计本机发布所需的包，Windows 上还会准备 Native AOT 依赖。更换 SDK、修改项目文件或包配置、清理依赖缓存后需重新运行。使用本地包源时，将 `-NuGetSource` 传给这个脚本。`publish.ps1` 和 `release.ps1` 均使用 `dotnet publish --no-restore`。

```powershell
pwsh -File ./install-dependency.ps1

# Windows 生成开发模板
pwsh -File ./publish.ps1 -TemplatesOnly -Output ./artifacts/transfer

# Windows 正式发布，当前提交需有对应标签
pwsh -File ./release.ps1 -Tag rel/beta/1.2.3.4
```

仅制作 Windows 套件安装器时需要 NSIS 3.11+，可指定 `-NsisPath`。生成 macOS DMG 前，在 Mac 上准备依赖，并在发布时用 `-Templates` 指定同版本的 Windows 正式模板。开发发布入口是 `publish.ps1`，旧版 `scripts/publish.ps1` 保留兼容。正式发布从当前提交的 `rel/stable/x.y.z.n` 或 `rel/beta/x.y.z.n` 标签推导版本，无标签试发时同时传入 `-Tag` 和 `-Force`。每次输出到独立目录并生成含 SHA-256 的 `package-manifest.json`。详见[发布说明](docs/release.md)。Mac 正式分发还需 Developer ID 和公证。

## 结构与运行方式

Windows Bootstrap 和独立卸载器采用 Native AOT。启动时只解压 Avalonia 向导、原生依赖及品牌资源。用户确认安装后，引擎才暂存应用。安装包使用独立的 16 MiB LZMA2 压缩块、大小受限的 JSON 索引和逐文件 SHA-256，尾部定位记录在可选的 PE 证书表之前。产品与卸载器分开压缩，额外开销按总文件大小减去产品压缩体积计算。

`src/` 下的 Core 定义计划，Dsl 和 Compiler 解析源码并扫描文件，Packaging 与 Signing 负责 PE 资源、压缩及签名。Engine 和 Platform.Windows 处理安装记录、回滚、快捷方式及注册表。Studio 和 Setup 复用 Wizard。Bootstrap、Setup 和 Uninstall 构成安装端。

## 产品配置

- [AegiNext](examples/AegiNext.nsiw) 要求桌面、导出、CLI 和 MCP 四个程序齐全。正式脚本在产品仓库的 `scripts/publish/`。使用 `publish.ps1 -CreateInstaller -Installer nano` 打包，支持 GPLv3 协议页和可选的 PATH、工程文件关联。
- [Danmu Neo](examples/DanmuNeo.nsiw) 与 [Danmu Panel](examples/DanmuPanel.nsiw) 提供独立示例。外部仓库用 `--define` 指定 `Payload` 和 `Icon` 的绝对路径。两个产品原发布脚本保持不变。
- [Nano Installer 旧示例](examples/NanoInstaller.nsiw) 用于测试布局 1 和 PATH 任务。正式 Windows 工具套件由 NSIS 安装。

[图标源文件](assets/NanoInstaller.Source.png) 使用项目方提供的 Debumori 作为设计元素，保留了[生成说明](assets/NanoInstaller.prompt.txt)和[导出脚本](scripts/export-icons.ps1)。生成的产品包使用各自品牌资源。
