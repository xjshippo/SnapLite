# 轻截 SnapLite

Windows 10 / 11 x64 托盘截图工具。C++ Win32 托盘负责热键和首屏预览，按需启动 C# WinForms 编辑器。运行需要 .NET Framework 4.8 或 4.8.1。将 **SnapLite.exe 和 SnapLite.Editor.exe 放在同一目录**，只启动 SnapLite.exe。升级旧版时先从托盘退出，原有配置继续生效。

## 下载安装

打开 [GitHub Releases](https://github.com/xjshippo/SnapLite/releases/latest)，下载以 `win-x64-Setup.exe` 结尾的安装包。先从托盘退出旧版，再双击安装。安装程序只为当前用户安装，自动创建开始菜单快捷方式。启动后按 **Alt+A** 截图。原便携版如已开启自启，请先关闭该项，安装后再在新版托盘菜单中开启。

安装包未做代码签名。可用 PowerShell 的 `Get-FileHash` 对照发布页的 SHA-256。通过 Windows 设置卸载会保留截图和个人配置。

## 从源码快速开始

构建需要 MSYS2 UCRT64 的 x64 GCC 工具链。在 MSYS2 UCRT64 终端运行 `pacman -S --needed mingw-w64-ucrt-x86_64-gcc mingw-w64-ucrt-x86_64-binutils`，将安装目录下的 `ucrt64\bin` 加入 PowerShell 的 PATH，确认可以找到 g++ 和 windres。仅运行编译好的程序无需安装工具链。

在 Windows PowerShell 中执行以下命令，编译并启动轻截。也可以通过 GitHub 的 **Code → Download ZIP** 下载源码，解压后在项目根目录执行第三行命令。

~~~powershell
git clone https://github.com/xjshippo/SnapLite.git
Set-Location SnapLite
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Run
~~~

如需打包，请使用 Inno Setup 6.7.3，将 ISCC.exe 所在目录加入 PATH，在项目根目录执行以下命令。安装包输出到 `obj\packages`，与 `bin` 中的便携版分开存放。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test -OutputDir obj\release
if ($LASTEXITCODE -eq 0) { ISCC.exe setup.iss }
~~~

项目采用 [MIT 许可证](LICENSE)。欢迎通过 [GitHub Issues](https://github.com/xjshippo/SnapLite/issues) 提交问题。反馈截图问题时，请先移除个人信息和敏感画面。

## 启动

双击 **bin\SnapLite.exe**，或在项目根目录的 PowerShell 中运行

~~~powershell
.\bin\SnapLite.exe
~~~

启动后在系统托盘显示绿色取景框图标，主界面只在截图或打开设置时出现。按 **Alt+A**，拖出矩形，松开鼠标后按 **Enter**，即可在其他应用粘贴。左击托盘图标也可以立即截图。若热键已被微信等应用占用，请右击托盘图标，选 **设置**，点击热键输入框并按新组合键，然后保存。

右键托盘菜单包含立即截图、设置、打开截图目录、开机自启和退出。开机自启默认关闭，用户打开开关时才写入当前用户注册表项。移动 EXE 后请在新位置重新开启。程序限制为同一登录会话内单实例。

## 截图与标注

| 操作 | 效果 |
| --- | --- |
| 移动鼠标、单击 | 高亮并选取鼠标下的可见顶层窗口，桌面区域默认选中所在屏幕 |
| 拖拽、拖动边或角 | 自由框选、八向调整尺寸。放大镜显示原图像素、RGB、HEX、实际宽高 |
| 拖动选区内部 | 移动裁剪框。已选标注工具时可按住空格拖动，或再次点击该工具取消选中 |
| 在选区外重新框选 | 替换选区并清空原有标注 |
| 矩形、椭圆、箭头、画笔、马赛克 | 选工具再拖动。工具栏第二行可挑选颜色和三档粗细，马赛克使用粗细调整像素块大小 |
| 文字 | 在选区内单击输入。Shift+Enter 换行，Enter 或点击别处提交，提交后再按 Enter 复制 |
| Ctrl+Z、Ctrl+Y 或 Ctrl+Shift+Z | 撤销、重做。撤销后继续添加标注会清除重做历史 |
| Enter、双击选区、绿色对勾 | 复制到系统剪贴板并退出截图 |
| Ctrl+S 或保存图标 | 将选区直接保存为 PNG 并退出截图。以毫秒时间戳命名，同名追加序号 |
| 图钉 | 将合成结果置顶。拖动移动，滚轮缩放，右击可复制、保存、恢复原始大小或关闭。Esc 或双击关闭贴图 |
| Esc、右击遮罩、关闭按钮 | 取消截图 |

未框选时，Enter 和 Ctrl+S 对当前高亮的窗口生效。选区移动或缩放时，标注仍与原图内容对齐，超出选区的部分不导出。放大镜和工具栏只在预览中出现，绘制标注时会收起放大镜。贴图缩放只影响显示，复制、保存使用原始分辨率。

以下预览由程序对合成桌面绘制。

![选区、取色放大镜与工具栏](docs/selection.png)

![文字、箭头和矩形标注](docs/annotations.png)

## 配置

首次启动生成 **%LOCALAPPDATA%\SnapLite\config.json**，默认保存在 Windows 的“图片”文件夹下的 **SnapLite** 子目录。若“图片”已重定向到 OneDrive 等同步目录，保存的 PNG 将位于该目录。需要本地存放时，可在设置中选择其他文件夹。只复制或贴图时不会自动存盘。

~~~powershell
notepad.exe "$env:LOCALAPPDATA\SnapLite\config.json"
~~~

可参考 [config.example.json](config.example.json)。例如要把热键改为 Ctrl+Shift+S，文件保存在 D 盘的 Captures 中，可写入

~~~json
{
  "hotkey": "Ctrl+Shift+S",
  "saveDirectory": "D:\\Captures"
}
~~~

- 采用 UTF-8。路径须为绝对路径，可使用 %USERPROFILE% 等环境变量，JSON 路径中的反斜杠需要写成两个。省略 saveDirectory 会恢复系统“图片”下的默认目录。
- 热键支持 Ctrl、Alt、Shift、Win 搭配字母、数字、Space、Insert、PrintScreen、F1–F24。F12 除外。功能键和 PrintScreen 可以单独使用。系统保留或已占用的组合可能无法注册。
- 设置面板保存后立即切换。原生托盘侦听配置目录，合并约 300 毫秒内的连续写入后自动重载。程序先尝试新热键，再写临时文件并原子替换，最后释放旧热键。注册或保存失败时继续使用旧绑定。
- 外部文件语法错误或键位冲突时，本次变更不会应用，程序不会重写外部编辑内容。首次启动就有冲突时仍可从托盘截图并更换热键。
- 开机自启单独读取和写入 HKCU\Software\Microsoft\Windows\CurrentVersion\Run 下的 SnapLite 值。

## 源码构建与测试

使用 Windows PowerShell 5.1，在项目根目录执行。重新构建前请从托盘退出正在运行的同路径 EXE。

~~~powershell
# 编译到 bin\SnapLite.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 编译并启动
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Run

# 编译并执行合成数据测试
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test

# 额外执行 Win32 实机集成测试
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Smoke
~~~

构建脚本使用 %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe 和 C# 5 生成图标与编辑器，使用 windres 和 g++ 编译原生托盘。两个程序均嵌入 DPI 清单。无需另装 dotnet SDK。分发时复制 bin 下的两个 EXE。obj 是中间输出目录，包含测试程序和合成预览图。

-Test 检验负坐标、窗口层级、选区几何、预览手势接续、不同 DPI 下的工具栏位置、配置读写、六种标注、裁剪像素、PNG 和剪贴板数据对象。它不写入系统剪贴板。

-Smoke 需要可交互的 Windows 桌面，并包含 -Test 的全部检查。隔离测试在 obj\integration 下运行，短暂注册 Ctrl+Alt+Shift+F22 和 F23，验证注册失败回滚和配置热更新，显示多次短暂的截图遮罩和贴图。测试不会保存真实桌面内容、更改开机自启或改写用户配置。请在测试结束前暂停鼠标键盘操作。

性能输出中的 WorkingSetPrivate 是私有工作集字节数。Preview 从处理 WM_HOTKEY 开始计时，到原生预览第一次完成绘制。Editor 到 WinForms 遮罩完成首次更新。两者均为应用侧耗时，实际显示还受桌面合成和刷新率影响。

## 架构

~~~text
src/
  Native/
    Tray.cpp            单实例、托盘、配置目录通知、自启及子进程管理
    Hotkey.h            热键注册、切换与回滚
    Preview.h           窗口快照、BitBlt、共享位图和启动期间的预览输入
    SnapLite.rc         托盘图标、版本和清单资源
  App/
    Program.cs          截图、设置、配置同步及目录操作的按需进程入口
    Output.cs           剪贴板数据与 PNG 文件输出
  Platform/
    Hotkeys.cs          快捷键解析与规范化
    DesktopCapture.cs   DPI、物理显示器布局、冻结帧及窗口命中
    SharedFrame.cs      映射原生位图、校验布局、接续预览手势
  Config/
    SettingsStore.cs    配置校验、读取与原子写入
  Core/
    Geometry.cs         屏幕和图像坐标转换、移动、缩放与命中测试
    Annotations.cs      标注命令及撤销重做历史
  Rendering/
    Composer.cs         标注绘制、裁剪和导出合成
  UI/
    Overlay.cs          选区状态、鼠标键盘输入和行内文字编辑
    Overlay.Paint.cs    遮罩、八个控制点、取色放大镜
    Toolbar.cs          浮动工具栏、图标、色板及线宽
    SettingsForm.cs     热键录入与目录选择
    PinForm.cs          独立置顶贴图
  app.manifest          Per-Monitor V2 与普通用户启动声明
tests/                  无外部依赖的测试入口和遮罩交互测试
tools/IconBuilder.cs    多尺寸图标生成器
config.example.json     配置示例
build.ps1               构建、测试、启动入口
~~~

### 模块边界

1. 原生托盘通过 MsgWaitForMultipleObjectsEx 等待消息、目录变更与子进程退出。启动和配置修改时短暂运行编辑器的配置同步模式。热键由托盘持有，最近一次生效的配置保存在匿名共享内存中。
2. WM_HOTKEY 触发原生预览，同时启动编辑器。按 Z 序枚举可见窗口并一次性读取虚拟桌面，窗口边框优先使用 DWM 可见边界。共享内存前 64 KiB 保存布局、窗口和手势，后续是自上而下的 32 位 DIB。编辑器等待首帧完成事件后直接映射位图，接续早期拖选、取消或导出操作。
3. Overlay 管理框选、移动、缩放和绘制。History 保存标注命令和当前历史位置。Composer 在预览和最终合成中共用绘制函数，冻结原图不随标注改变。
4. 截图结束时解除整屏映射并退出编辑器。每张贴图只持有合成结果的副本，所在进程保留至贴图关闭。设置窗口也在独立进程运行。退出托盘时会关闭同一作业对象下的子进程。

### DPI、负坐标与拼接

- 清单在创建窗口前声明 PerMonitorV2，UI 线程再设置 DPI 感知上下文。EnumDisplayMonitors 的矩形并集给出物理虚拟桌面边界。BitBlt 从并集的左上角读取，屏幕间无显示器的空洞填黑。
- 例如左屏起点为 (-2560, -360)，主屏起点为 (0, 0)，主屏左上角在冻结图中为 (2560, 360)。屏幕坐标减虚拟桌面原点得到图像坐标，贴图定位时加回原点。
- 选区边界按左闭右开、上闭下开处理。画布、取色和导出均用原图物理像素。工具栏按选区交叠面积最大的显示器定位，放大镜及控制点按指针所在显示器的 DPI 绘制。遮罩忽略会缩放画布的 WM_DPICHANGED 建议尺寸，显示器布局改变时取消本次截图。

## 验收与边界

- **剪贴板**。框选后画一支箭头，按 Enter，在画图中粘贴，核对宽高和标注。按 Esc 取消下一次截图后，之前的剪贴板内容应保持不变。
- **混合缩放实机**。将副屏放在主屏左侧或上方，分别使用 100% 与 150% 缩放。跨屏双向框选并调整八个控制点，核对放大镜的宽高与 PNG 分辨率，确认边缘无偏移且贴图回到原处。
- **热键冲突**。录入已被其他应用占用的热键，原绑定应继续生效。修正配置后无需重启。
- **范围限制**。当前通过 GDI 捕获普通 Windows 桌面。安全桌面、受保护视频或部分独占全屏内容可能无法获取。自动选窗依据顶层窗口的矩形，不解析控件或网页元素。马赛克属于像素化效果，处理敏感内容时建议直接裁掉对应区域。
