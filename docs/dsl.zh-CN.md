# Nano Installer 项目格式

[English](dsl.md) · [默认项目](../templates/Default.nsiw) · [产品示例](../examples/)

一份 `.nsiw` 描述一个 Windows x64 安装项目。Studio 和 CLI 共用解析、检查和打包流程。项目采用声明式配置，支持内置操作，不加载第三方插件或任意脚本。

## 第一个项目

将以下内容保存为 `Editor.nsiw`。准备好包含 `Editor.exe` 和 `tools/editor-cli.exe` 的应用发布目录。若要让用户自行决定是否将命令行工具加入 PATH，可以追加[向导示例](#向导)中的勾选框。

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

`--syntax-only` 检查结构、类型与引用，适合尚未准备发布目录的设计阶段。完整验证还会扫描安装文件、目标路径和品牌资源。使用 `--json` 获取结构化诊断，行号与列号从 1 起算。项目错误返回退出码 3。`nano-installer format Editor.nsiw` 会就地规范排版，保留注释与分节顺序。Studio 的单字段编辑会保留其他行的原有格式。

## 语法和变量

- 文件使用 UTF-8，每行一项 `Key=Value`。分节、键、标识符忽略大小写，枚举值使用文档中给出的拼写。单例节写作 `[Setup]`，多项配置写作 `[Files.App]`。同节内的键和同类项的标识符均须唯一。
- `;` 可用于行尾和独占一行的注释，`#` 仅用作行首注释。包含分号或首尾空白的值用双引号包裹，连续两个双引号表示字面的双引号。Windows 路径中的反斜杠无需转义。等号后的 `#3459D7` 会作为颜色值解析。
- 在 `[Variables]` 中用 `Name=build:类型:默认值` 或 `Name=runtime:类型:默认值` 声明变量。`Name=value` 等同于构建期字符串。类型有 `string`、`path`、`bool` 和带符号 32 位整数 `int`。布尔值为 `true`、`false`。用 `${Name}` 引用构建变量，用多组 `--define Name=Value` 覆盖默认值。默认值可以引用其他构建变量，未定义和循环引用会中止编译。
- 运行变量直接写在绑定和条件里。内置名称包括 `Scope`、`Directory`、`Language`、`LaunchApplication`、`Task.DesktopShortcut`、`Task.StartMenuShortcut`、`Component.Id`、`Task.Id`。安装范围为 `CurrentUser` 或 `AllUsers`。条件支持带引号的字符串、布尔值、整数、`!`、`&&`、`||`、括号、忽略大小写的 `==` 和 `!=`，以及整数比较 `<`、`<=`、`>`、`>=`。布尔表达式两侧都检查变量名。

## 运行期表达式

用 `${Name}` 展开构建变量，用 `{{表达式}}` 显示运行时结果。可插值的字段包括窗口的 `Title`、页面的 `Title`、`StepTitle`、`Description`、`Text` 和控件的 `Text`，包括各语言后缀。先选择语言，再计算文本。用 `{{{{` 和 `}}}}` 显示字面量 `{{` 和 `}}`。用户输入不会被当成另一段表达式。

在布局 2 的确认页中，保留 `[Pages.Summary]` 和 `Type=Summary`。确认页的每个值都是独立控件，原来的 `[Controls.*]` 下的 `Type=Summary` 已移除。可参考[默认模板](../templates/Default.nsiw)中的 `SummaryArea` 和以下写法。

```ini
[Computed]
IsMachine=Scope == 'AllUsers'
DataPath=path(System.AppData, Product.Id)
Shortcuts=join(' · ', if(Task.DesktopShortcut, '桌面', ''), if(Task.StartMenuShortcut, '开始菜单', ''))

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

- `[Computed]` 中每个键定义一个只读计算结果。通过 `Computed.Id` 在其他表达式、条件或布局 2 的文字绑定中引用。控件输入和 `Toggle` 只能修改可写绑定。计算值与组件、任务可前向引用，禁止循环，依赖深度上限为 64。被条件隐藏的选项在当前有效选择中为假，重新显示时保留先前勾选。
- `Condition` 和计算值直接写表达式。`if(条件, 成立值, 否则值)` 要求布尔条件和同类型分支。编译器验证所有分支和所有语言，运行时只计算命中分支。`&&`、`||` 短路求值。字符串用单引号包裹，连续两个单引号表示字面的单引号。
- `path(基路径, 片段, ...)` 使用 Windows 分隔符拼接显示路径。`join(分隔符, 文本, ...)` 跳过空串。`formatBytes(整数)` 用二进制单位格式化字节数。这些函数均不会创建、枚举或删除文件。
- 产品信息为 `Product.Id`、`Product.Name`、`Product.Version`、`Product.Publisher`。安装动作、文件和选择条件可引用产品信息、运行变量、`Scope`、`Directory`、`Language`、启动选项和有效任务、组件。
- 仅界面可使用 `Install.DefaultDirectory`、`Install.Drive`、`Install.IsUpgrade`、`System.AppData`、`System.LocalAppData`、`System.ProgramFiles`、`Selection.Components` 和 `Selection.Tasks`。最后两项是本地化的已选名称清单。
- `Disk.RequiredBytes` 为整包暂存所需字节数，`Disk.AvailableBytes` 为目标盘可用字节数。用 `Disk.HasRequired`、`Disk.HasAvailable` 控制行可见性。Studio 使用模拟 Windows 目录和可用空间，扫描前模拟所需空间，校验后使用扫描结果。这些值也仅供界面使用。

## 产品和文件

| 分节 | 字段与行为 |
| --- | --- |
| `[Setup]` | 必填 `Id`、`Name`、`Version`、`EntryPoint`。跨版本保持产品 ID 不变。入口使用包内 `.exe` 的相对路径。`Publisher`、`DirectoryName` 默认取名称。`Architecture` 为 `win-x64`。`Icon` 指向构建机上的 `.ico`。 |
| `[Setup]` 版本 | 产品版本写作 `x.y.z` 或 `x.y.z-prerelease`。`FileVersion` 为 `x.y.z.build`，各段取 0 至 65534，构建号默认为 0。`Tag` 用于标识签名发布。AegiNext 的 `rel/beta/1.2.3.4` 对应 `Version=1.2.3-beta.4`，渠道序号和 Windows 构建号独立。 |
| `[Setup]` 默认项 | `Scope=CurrentUser`、`DesktopShortcut=false`、`StartMenuShortcut=true`、`LaunchApplication=true`。升级时沿用探测到的安装范围和目录。 |
| `[Files.Id]` | `Source` 是文件或目录，可用相对项目的路径或构建机绝对路径。`Target` 是安装子目录，默认 `.`。保留文件相对层级。`Include`、`Exclude` 和 `Required` 以逗号分隔，针对源目录内的相对路径匹配，排除规则优先。每条必需规则都要命中至少一个入包文件。`KeepEmptyDirectories=true` 保留源目录内的空子目录。 |
| `[Directories.Id]` | 用 `Path` 显式创建相对安装目录，可用于空目录。 |
| `[Components.Id]` 和 `[Tasks.Id]` | 支持 `Name`、`Selected`、`Required` 和 `Condition`。必选项不可取消。文件、目录、快捷方式、注册表项和内置操作都可设置 `Component=Id` 及 `Condition`，两项同时配置时均需满足。 |

`*` 匹配单段路径内的任意多个字符，`?` 匹配单个字符，`**` 可跨越目录。`**/*.json` 包含根目录下的 JSON 文件。编译器会拒绝目标路径越界、Windows 设备名、大小写冲突、符号链接和目录连接。根目录名称 `Uninstall.exe`、`install-state.ini`、`.nano-install.json`、`.nano-transaction` 留给安装器使用。

## 向导

### 布局 2

用 `nano-installer init App.nsiw --template Modern` 创建可编辑工程。其他选项为 `Classic`、`Brand`、`Minimal`、`Quick`、`Components`、`Blank`。参阅[五步向导](../templates/Default.nsiw)、[单页安装](../templates/layouts/Minimal.nsiw)、[可展开的高级选项](../templates/layouts/Quick.nsiw)和[产品示例](../examples/AegiNext.nsiw)。`Blank` 是用于设计的草稿，需要补齐安装入口、取消、失败恢复和完成操作才能通过校验。

| 分节 | 用法 |
| --- | --- |
| `[Window]` | `Width`、`Height`、`MinWidth`、`MinHeight` 为设备无关像素。`CanResize` 控制缩放，`Title` 可带语言后缀。`Icon` 使用图片，PE 图标仍由 `Setup.Icon` 指定。 |
| `[Layout]` | `Version=2`，`Root` 指向共享树根节点，`StartPage` 指向按 `Order` 排序的第一个交互页，必须无条件可见。布局只渲染声明的内容。 |
| `[Pages.Id]` | `Type` 可用 `Custom` 或下文列出的旧版页面类型。`Title`、`StepTitle`、`Text`、`Description` 可本地化。`Next` 可指定后续页，默认使用下一个可见交互页。`Condition` 控制可选页面。 |
| `[Controls.Id]` | `Scope=Shared` 表示共享区域。`OnPage` 可填一个或多个页面 ID，用逗号分隔。例如 `OnPage=Welcome,Options` 将该节点及其子树限定在这两页。留空或省略时不限制页面。页面元素指定 `Page=Welcome`。使用 `Parent` 引用同一范围内的容器。共享树中必须有一个 `PageHost`。 |
| `[Styles.Id]` | 用 `Style=Id` 引用。局部字段覆盖样式。可设置宽高及上下限、对齐、`Margin`、`Padding`、`Spacing`、`FontSize`、`FontFamily`、`FontWeight`、`TextAlignment`、`Stretch`、`Background`、`Foreground`、`BorderBrush`、`BorderThickness`、`CornerRadius`、`Opacity`。颜色支持 `#RRGGBB` 和 `#AARRGGBB`。 |

容器有 `Grid`、`StackPanel`、`Border`、`Canvas`、`WrapPanel`、`DockPanel` 和 `ScrollViewer`。网格支持 `Rows=Auto,*,48`、`Columns=2*,*`，用 `Row`、`Column`、`RowSpan`、`ColumnSpan` 放置元素。自由画布使用 `X`、`Y`，停靠容器用 `Dock`。可用 `Visible=false` 隐藏，`Locked=true` 锁定编辑。`Condition` 和 `State` 同时满足才显示，多个状态用逗号分隔。

通用控件包括 `Image`、`Text`、`Button`、`RadioButton`、`CheckBox`、`TextBox`、`ComboBox`、`Icon`、`Separator`、`Spacer`、`ProgressBar`。文字可绑定 `ProductName`、`Version`、`Publisher`、`PageTitle`、`PageDescription`、`PageText`、`Directory`、`Operation`、`Status`、`Error` 或运行变量。图片可绑定 `Logo`、`Banner` 或使用 `Source`。安装控件有 `DirectoryPicker`、`ScopeSelector`、`ComponentList`、`TaskList`、`ShortcutOptions`、`StepList`、`LanguageSelector`、`StatusText`、`ErrorText`、`LicenseViewer`、`DiskSpace`。

- `Ready` 可使用按钮动作 `Next`、`Back`、`GoTo`（配 `Target`）、`Browse`、`Toggle`（绑定运行时布尔变量）、`Install` 或 `Cancel`。前进不得绕过许可页，许可页必须有 `LicenseViewer`。
- 在布局 2 的 `Type=License` 页上设置 `LicenseFile=../../LICENSE`。可另设 `LicenseFile.zh-CN` 等本地化版本。文件须为非空 UTF-8 纯文本，最大 4 MiB，原样嵌入安装包。文件和内联正文只能选其一。勾选后若正文变化，需重新确认。
- `Installing` 必须能取消。`Failed` 需要显示 `ErrorText` 以及 `Retry`、`Cancel`。`Finished` 需要 `Finish`。必须提供不依赖动态条件的可达操作。可选的 `Progress`、`Finish` 页分别承载进度与失败、成功状态。缺省时切换安装发起页内的状态。
- 保存草稿允许操作链尚未连通。独立预览、`validate`（含 `--syntax-only`）及 `build` 均检查流程。

### 布局 1 兼容模式

没有 `[Layout]` 分节时适用以下规则。打开工程时保留原始文本。使用「编辑 → 转换为可编辑界面」展开内置界面，保留原控件、注释和翻译。转换后可一次撤销。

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

- `[Languages]` 的 `Supported` 可从 `en-US,zh-CN,ja-JP` 中选取，使用逗号分隔。可用 `Default` 指定默认语言。未指定时按系统语言匹配，再回退到列表首项。页面的 `Title`、`Description`、`Text`，控件的 `Text`，组件和任务的 `Name` 都支持语言后缀，并可保留无后缀的默认文案。
- `[Theme]` 可设置 `Mode=Light` 或 `Mode=Dark`。`Accent`、`Background`、`Foreground` 使用 `#RRGGBB`。`Logo` 和 `Banner` 支持 PNG、JPEG、WebP、BMP，构建时嵌入 `branding/`。
- `[Pages.Id]` 接受 `Type`、`Title`、`Description`、`Text`、`Order`、`Condition`。页面类型为 `Welcome`、`License`、`Options`、`Summary`、`Progress`、`Finish`。标准五步流程会补回缺少的内置页面，确认、进度和完成页始终保留。
- `[Controls.Id]` 必填 `Page`、`Type`。容器有 `Grid`、`StackPanel`、`Border`。其他可选类型为 `Image`、`Text`、`Button`、`RadioButton`、`CheckBox`、`TextBox`、`DirectoryPicker`、`ProgressBar`、`ComponentList`。`Parent` 必须指向同一页面中的容器。控件会添加在内置页面内容之后。
- 布局支持 `Order`、`X`、`Y`、`Width`、`Height`、`Margin`、`HorizontalAlignment`、`VerticalAlignment` 和 `Orientation`。坐标使用非负整数，尺寸使用正整数，外边距为 1、2 或 4 个逗号分隔的整数。其他属性包括 `Group`、`Checked`、`Source`、`Text`、`Condition`。按钮 `Action` 可选 `Next`、`Back`、`Cancel`、`Browse`、`Install`、`Finish`。
- `Binding` 可绑定 `Directory`、`AllUsers`、`DesktopShortcut`、`StartMenuShortcut`、`LaunchApplication`、`Task.Id`、`Component.Id` 或已声明的运行变量。

## 操作和输出

| 分节 | 字段与行为 |
| --- | --- |
| `[Shortcuts.Id]` | `Location` 选 `Desktop` 或 `StartMenu`，`Name` 采用不带 `.lnk` 的相对名称，`Target` 为包内文件或 `Uninstall.exe`，`Arguments` 可选。声明显式快捷方式后会替代默认集合。快捷方式可用 `WorkingDirectory` 指定包内目录，`.` 表示安装根目录，省略时使用目标所在目录。`Icon` 可为包内 ICO、EXE 或 DLL，`IconIndex` 为非负整数，默认 0。 |
| `[Environment.Id]` | `Type=AddToPath` 把 `Target` 指向的包内目录加入对应范围的 PATH，省略时为安装根目录。完整目录路径不能包含 `;` 或 `%`。标识符与 `Actions` 共享。可用 `Condition=Task.AddToPath` 关联同名任务，静默参数为 `/AddToPath`、`/NoAddToPath`。 |
| `[FileAssociations.Id]` | `Extension=.project` 将 `Target` 指定的包内 EXE（默认入口）加入“打开方式”，保留默认应用。安装目录和目标路径不能包含 `%`。`Name`、`Icon`、`IconIndex` 可选。环境变量、文件关联和 URL 协议支持 `Condition` 和 `Component`。 |
| `[UrlProtocols.Id]` | `Scheme` 使用不含冒号的自定义协议名。`Target`、`Name`、`Icon` 和 `IconIndex` 与文件关联相同。 |
| `[Prerequisites.Id]` | `Source` 指向离线 EXE 或 MSI，`Name` 为可选显示名称。按声明顺序检测和运行，与组件及任务选择无关。 |
| `[Registry.Id]` | `Key=Software\Vendor\Product`、`Name`、`Type`、`Value`。类型可选 `String`、`DWord`，由安装范围选择 HKCU 或 HKLM。卸载项由安装器管理。注册表值和快捷方式参数支持 `{app}`、`{scope}`。 |
| `[Actions.Id]` | `Type=AddToPath` 将包内 `Target` 目录加入 PATH，默认 `.`。`Type=Launch` 指定完成页启动的包内程序，默认取产品入口，可附 `Arguments`。 |
| `[Upgrade]` | `Legacy` 可选 `None`、`NSIS`。`RegistryId` 为旧卸载项标识。`AllowDowngrade=false` 禁止降级。只为对应的产品启用迁移。 |
| `[Uninstall]` | `Name`、`CreateShortcut` 控制默认的开始菜单卸载快捷方式。`CleanupText` 为 `[UninstallActions.Id]` 提供可本地化的勾选文案。 |
| `[Output]` | `FileName` 是单个 `.exe` 文件名。`CompressionLevel` 取 0 至 9，默认 5。 |
| `[Signing]` | `Thumbprint` 是 40 位证书指纹，需配合 RFC 3161 `TimestampUrl`。也可通过 `NANO_SIGN_THUMBPRINT` 和 `NANO_TIMESTAMP_URL` 提供。`KeyEnvironment` 存放环境变量名，默认 `NANO_SIGN_KEY`，该环境变量指向载荷目录之外的 P-256 私钥 PEM。分离签名需要 `Tag`，输出同名 `.sig.json` 旁车文件。 |

[AegiNext 示例](../examples/AegiNext.nsiw) 从相邻的 `aegi-next` 仓库读取图标和 GPLv3 正文。可用 `--define` 覆盖 `Payload`、`Icon`、`Logo` 和 `License`。[Danmu Neo](../examples/DanmuNeo.nsiw) 与 [Danmu Panel](../examples/DanmuPanel.nsiw) 以各自的 `Packaging/Windows` 为项目目录。[Nano Installer 自身示例](../examples/NanoInstaller.nsiw)包含可选的 PATH 任务。

## Windows 集成

以下片段假定工程包含 `Demo.exe`，构建机另有 `redist/runtime.exe`。只有勾选任务或传入 `/Task=Tools` 才会设置变量并注册协议。前置依赖单独检测。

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

### 命名环境变量与覆盖安装

`Type=SetVariable` 使用当前安装范围，变量名以 ASCII 字母或下划线开头，后续可用数字。`PATH` 仅用 `AddToPath` 修改。`Value` 是单行文本，支持 `{app}` 和 `{scope}`。安装器以普通字符串写入，不展开 `%NAME%`。不要把密钥放在工程、环境变量声明或命令行参数里。

- 首次启用时，同值保持原样，安装器不取得所有权。不同值在交互模式下询问是否覆盖，默认保留。`/S` 和 `--upgrade` 默认为 `/OnConflict=Keep`。`/OnConflict=Overwrite` 保存原值及类型后覆盖，`/OnConflict=Fail` 在冲突时中止。
- 升级只更新上次由本产品写入且仍未改变的值。用户编辑、删除或选择保留的值不会被升级覆盖。取消该任务或卸载时，未修改的自有变量恢复原值，原先不存在的则删除。该策略不会写入下次安装选项。

### URL 协议

`Scheme` 由 2 至 255 个字符组成，以 ASCII 字母开头，后续可用 ASCII 字母、数字、`+`、`-` 和 `.`，末尾不能是点。安装器按小写注册，拒绝保留名称或已有处理程序。打开命令固定为 `"应用路径" "%1"`。应用需要校验收到的 URI 和参数。仅为已实现协议解析的程序声明此项。

### 离线前置依赖

编译器将每个依赖单独嵌入安装包。把依赖文件放在应用目录以外，避免通过 `[Files]` 再次打包。Studio 预览只列出依赖。`inspect` 和 `build` 的 JSON 用 `prerequisiteBytes` 报告依赖压缩体积。

- 省略检测字段会在每次安装和升级时执行。`DetectKey` 使用 `Software\` 下的相对项，`DetectHive` 默认为 `HKLM`，也可选 `HKCU`，均使用 64 位视图。仅声明项时检查项是否存在，加上 `DetectValue` 则检查指定值是否存在。`MinVersion` 要求指定值为可解析的版本字符串，用两到四段数字比较，不足的段补零。达到要求则跳过。
- EXE 仅接收打包时指定的 `Arguments`。请使用供应商提供的静默参数。MSI 固定通过系统 `msiexec.exe /i <文件> /qn /norestart` 安装，不接受附加参数。`RequireAdmin` 默认关闭。启用后，即使主应用仅安装到当前用户，也会在需要时单独申请管理员权限，按包内声明重新提取并校验。
- 依赖返回 0 或 3010 后继续。产品安装成功且任一依赖要求重启时，安装器返回 3010，不自动重启。其他退出码或拒绝提权会阻止产品安装。取消时等待正在运行的依赖退出。已经安装的共享依赖不会随产品回滚或卸载。

## 可选卸载清理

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

`ProductAppData` 固定为发起卸载账户的 `%APPDATA%\<Setup.Id>`。**`Target=.` 会永久删除整个产品目录，包括用户放入的文件。** 也可写静态相对子目录，例如 `cache\preview`。禁止绝对路径、父目录、通配符、运行期插值和重解析点。卸载确认框展示实际目录，`CleanupText` 应说明将丢失哪些数据。

安装时按有效安装选项和假设用户同意时的条件筛选候选动作，写入带摘要的安装记录。所有候选动作共用一个默认未选中的复选框。只有用户明确勾选、最后一份安装成功卸载且没有待恢复安装时，才由原普通权限进程清理。静默卸载、升级、恢复、取消、直接提权或主卸载失败时保留数据。清理出错会单独提示。详见 [Windows 验收](windows.md)。

CLI 与 Windows 模板应配套重新构建。布局和协议仍为 2，模板清单必须声明 `expressions`、`uninstallActions`、`windowsIntegration`、`licenseFiles`、`environmentVariables`、`urlProtocols` 和 `prerequisites`。
