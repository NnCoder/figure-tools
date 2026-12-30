<p align="center">
  <img src="Assets/FigureTools.png" width="88" alt="指尖工具图标">
</p>
<h1 align="center">指尖工具 · FigureTools</h1>
<p align="center">按下鼠标中键，在光标旁打开你的 Windows 工具箱。</p>
<p align="center">
  <a href="https://github.com/NnCoder/figure-tools/releases/latest"><img alt="GitHub 最新版本" src="https://img.shields.io/github/v/release/NnCoder/figure-tools?label=Release&amp;color=225ec8"></a>
  <a href="https://github.com/NnCoder/figure-tools/actions/workflows/release.yml"><img alt="发布工作流状态" src="https://github.com/NnCoder/figure-tools/actions/workflows/release.yml/badge.svg"></a>
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/license-MIT-087e73"></a>
</p>

<p align="center">
  <strong><a href="https://github.com/NnCoder/figure-tools/releases/latest">下载 Windows x64 完整版</a></strong> ·
  <a href="https://github.com/NnCoder/figure-tools/releases/download/v1.7.2/FigureTools-1.7.2-win-x64-setup.exe">v1.7.2 安装包</a> ·
  <a href="#插件开发">开发插件</a> ·
  <a href="https://github.com/NnCoder/figure-tools/issues">反馈问题</a>
</p>

FigureTools 是一个用 C# 和 WPF 开发的桌面工具箱。选中日志里的时间戳，按下鼠标中键，点击「时间戳」就能看到对应日期。需要测试数据时，把光标放进输入框，点击「插入 UUID」即可直接写入。

<p align="center">
  <img src="docs/images/quick-start.gif" width="576" alt="鼠标移到日志中的毫秒时间戳，双击选中，按中键唤起工具箱，点击「时间戳」查看本地日期时间">
</p>

## 快速开始

从 v1.7.2 起，在 Windows「已安装的应用」中确认卸载后，卸载程序会自动退出当前安装目录下的指尖工具。请在确认前保存工具中的输入。若程序无响应，可从托盘手动退出后重试。

在 [最新发布页](https://github.com/NnCoder/figure-tools/releases/latest) 的 Assets 中选择 Windows x64 版本。两种版本均包含 .NET 桌面运行时、身份证号生成插件和 GUID 示例插件。升级前先从托盘退出旧版。

| 版本 | 使用方法 |
| --- | --- |
| [安装版 EXE](https://github.com/NnCoder/figure-tools/releases/download/v1.7.2/FigureTools-1.7.2-win-x64-setup.exe) | 运行安装向导，在开始菜单搜索「指尖工具」。默认安装到当前用户目录，可在 Windows 设置的「已安装的应用」中卸载。 |
| [便携版 ZIP](https://github.com/NnCoder/figure-tools/releases/download/v1.7.2/FigureTools-1.7.2-win-x64.zip) | 将整个压缩包解压到独立目录，双击 FigureTools.exe。 |

从便携版切换到安装版时，请将自装插件复制到新目录的 plugins 下。若已开启登录自启动，请在旧版关闭后到新版重新开启。


按鼠标中键打开面板，输入 `json` 或 `sjc` 搜索，用 ↑ ↓ 选择，按 Enter 打开。Esc 先清空搜索，再按一次隐藏面板。

如果中键已有其他用途，可在 **设置 → 唤起方式** 中改用鼠标侧键或全局热键。也可以随时左击托盘图标打开面板。

## 能做什么

| 场景 | 操作 |
| --- | --- |
| 查日志 | 在秒、毫秒、本地时间和 UTC 之间换算，或一键复制当前时间戳 |
| 计算日期 | 交换起止时间、计算时间差，或按年、月、天等单位推算日期 |
| 处理接口数据 | 格式化或压缩 JSON，定位语法错误，转换 URL 参数和 Base64 文本 |
| 处理开发数据 | 计算 SHA-256、SHA-512、MD5 摘要，转换二、八、十、十六进制 |
| 生成 UUID | 单击插入到光标处或替换选区，右键选择格式或批量生成 |
| 剪贴板历史 | 自动记录当前会话复制的文字、图片和文件。搜索或筛选收藏，双击或按 Enter 重新复制，再到目标窗口粘贴。支持暂停记录、删除和清空。 |
| 截图与贴图 | 打开「截图」，拖动框选，松开即在原位置顶。拖图片移动，拖四角等比缩放，双击恢复原始大小。滚轮围绕指针缩放，Ctrl + 滚轮调不透明度。右键可恢复 100% 大小、旋转、翻转、复制或关闭。截图时按 Esc 取消。 |
| 整理工具 | 固定四个常用入口，拖动排序，滚轮翻页或切换分组，按名称、关键词和拼音首字母搜索 |

### 选中文字直接使用

在编辑器中选中一段 JSON，通过鼠标按键或全局热键唤起面板，打开「JSON 格式化」即可带入选区。单击面板上的「已选 … 字符 ×」可取消本次填入。在 **设置 → 面板行为** 中可以全局关闭取词。

程序通过 Windows UI Automation 读取单个选区，取词过程不占用剪贴板。密码框、多个选区、超过 50 万字符或应用未公开选区时，会保留工具已有输入。直接从托盘打开面板会跳过取词。

<details>
<summary>更多操作和设置</summary>

- **鼠标与键盘**　按住 Shift 点击可放行原鼠标操作。键盘支持 Ctrl、Alt 或 Win 搭配字母、数字或空格，也可单按 F1 至 F11。两个唤起方式可同时启用。
- **面板行为**　可分别设置点击外部时隐藏面板、关闭工具库。开启登录自动启动并关闭启动显示后，程序会在托盘运行。移动程序前请关闭自启动，移动后再开启。
- **布局**　右键工具可固定、重命名、移动或隐藏。工具库可恢复隐藏项。分组、排序、常用位置和最近使用保存在 `%LOCALAPPDATA%\FigureTools\layout.json`。
- **工具窗口**　可置顶，按 Esc 返回工具箱。关闭后保留本次运行的输入。复制秒戳和毫秒戳会覆盖剪贴板。
- **日期输入**　支持 `yyyy-MM-dd`，可附加时分秒和毫秒。选中单个日期进入日期加减，选中两行时间进入时间差计算。年月按日历计算，目标日期不存在时取月末。天按 24 小时计算。
- **UUID**　部分自绘编辑器和高权限程序可能拒绝模拟输入。无法确认输入位置时可在生成窗口手动复制。

</details>

## 安装插件

从本源码构建时，时间戳、日期计算器、UUID 等十项工具由标准工具插件包提供，截图与贴图共用一个独立插件入口。宿主启动后监听程序目录下的 `plugins` 文件夹。替换标准工具包会一起更新包内工具；单独更新截图插件只影响截图和贴图。已有固定位置、分组、别名和使用排序沿用原工具 ID。

从旧版迁移到全插件架构，需要先更新并重新启动一次主程序。此后兼容当前宿主接口的工具插件可直接热更新。

插件会以当前用户权限运行，放入监听目录后即可执行构造代码。**请只安装来自可信来源的插件。**

| 插件形式 | 安装方法 |
| --- | --- |
| 单个 DLL | 打开「工具库 → 安装 DLL」，或将 DLL 放到程序旁的 `plugins` 目录 |
| 包含依赖和资源的文件夹 | 选择「工具库 → 安装文件夹」，或将整个文件夹复制到 `plugins` 下 |

程序自动检测文件变化，也可以点击「刷新插件」查看加载错误。每个一级文件夹对应一个插件包。包内有多个 DLL 时，主 DLL 与文件夹同名，例如 `plugins/Example/Example.dll`。托管依赖与主 DLL 并排放置，资源保留原目录结构。

更新或停用插件前请保存输入，相关窗口会关闭。通过「安装 DLL」更新时，程序会先验证再替换文件。直接覆盖的版本加载失败时，本次运行会继续使用旧版，请在重启前修复磁盘文件。右键工具选择「卸载插件」可停用整个插件包。

## 从源码运行

使用 Windows 和 [.NET 9 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/9.0)。在 PowerShell 中执行以下命令。

~~~powershell
git clone https://github.com/NnCoder/figure-tools.git
cd figure-tools
dotnet run --project FigureTools.csproj -c Release
~~~

### 构建与测试

在仓库根目录执行。发布到已有的 `dist` 目录前，请先从托盘退出正在运行的版本。

~~~powershell
dotnet publish FigureTools.csproj -c Release -o dist
dotnet dist/FigureTools.dll --self-test
dotnet build Example/Example.csproj -c Release
dotnet dist/FigureTools.dll --check-plugins Example/bin/Release/net9.0-windows/Example.dll
~~~

自测覆盖时间运算、工具视图、分页、分组、搜索和布局读写。插件测试使用临时目录验证自动加载、更新失败回退、窗口清理和停用。

<details>
<summary>Windows 桌面交互检查</summary>

在可交互的桌面运行以下检查。部分检查会打开测试窗口并切换焦点。热键检查会短暂注册 Ctrl + Alt + Shift + F9 和 F10。

~~~powershell
dotnet dist/FigureTools.dll --check-hook
dotnet dist/FigureTools.dll --check-startup
dotnet dist/FigureTools.dll --check-dismiss
dotnet dist/FigureTools.dll --check-selection
dotnet dist/FigureTools.dll --check-insert
~~~

</details>

## 插件开发

从 [示例项目](Example/Example.csproj) 开始。示例包含带窗口的「生成 GUID」和单击执行的「复制 GUID」。构建后，在工具库安装 `Example/bin/Release/net9.0-windows/Example.dll` 即可体验两种入口。[查看示例源码](Example/GuidTool.cs)

插件使用 WPF 类库，引用主项目，入口类需要公开且具备无参构造函数。下面的动作会在点击后将一个 GUID 写入剪贴板。

~~~csharp
using System;
using System.Windows;
using FigureTools;

public sealed class CopyGuid : IQuickAction
{
    public string Name => "复制 GUID";
    public void Execute() => Clipboard.SetText(Guid.NewGuid().ToString());
}
~~~

| 接口 | 用途 |
| --- | --- |
| [ITool](PluginHost/Contracts.cs) | 通过 `CreateView()` 创建界面，后续打开时复用 |
| [IQuickAction](PluginHost/Contracts.cs) | 点击入口后调用 `Execute()` |
| [IToolInfo](PluginHost/Contracts.cs) | 指定分组、关键词和图标 |
| [ISelectedTextTool](PluginHost/Contracts.cs) | 在视图创建后、显示前接收本次选中文字 |

程序集名和完整类型名共同标识工具。更新时保持这两个名称稳定，可保留用户的固定位置、排序和别名。建议实现 `IDisposable`，在停用时释放计时器、事件订阅和后台任务。更多示例见[身份证号生成插件](Plugins/IdCard/IdCardTool.cs)。

## 参与贡献

欢迎通过 [Issues](https://github.com/NnCoder/figure-tools/issues) 报告问题或提出新工具需求。反馈问题时请附上 Windows 版本、指尖工具版本、复现步骤和预期结果。涉及选中文字时，请用脱敏样例。

提交 Pull Request 前请运行相关自测。涉及界面改动时，请附上截图或操作动图。

<details>
<summary>维护者发布流程</summary>

将 [FigureTools.csproj](FigureTools.csproj) 的 `Version` 更新到目标版本，提交并推送到 main，再推送同版本标签。以下以 v1.7.3 为例。

~~~powershell
git tag v1.7.3
git push origin v1.7.3
~~~

[发布工作流](.github/workflows/release.yml) 会核对版本、构建 Windows x64 自包含包、解压自测，使用 Inno Setup 6 编译安装包并验证安装、自测和卸载，将 EXE、ZIP 和各自的 SHA-256 校验文件上传至 [GitHub Releases](https://github.com/NnCoder/figure-tools/releases)。也可以在 Actions 中手动输入已有标签重新构建。

</details>

## 许可证

指尖工具采用 [MIT 许可证](LICENSE)。Copyright © 2026 LittleTao.
