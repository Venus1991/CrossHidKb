# CrossHID

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

用电脑键盘控制手机：打字、刷视频、鼠标指针。手机端零安装，配对后系统识别为蓝牙键盘 / 触摸屏 / 鼠标。

Control your phone with your PC keyboard: type text, scroll short videos, and move a pointer. Nothing to install on the phone — it appears as a native BLE keyboard / touchscreen / mouse.

> **截图 / Screenshot**：`docs/screenshot.png`（上传前请替换为实际界面截图 / replace with a real UI screenshot before publishing）

---

## 特性 / Features

- **三合一 HID**：键盘打字（Report ID 1）+ 触摸滑动（ID 2）+ 鼠标指针（ID 3），一套服务全覆盖。
- **手机零安装**：PC 作为 BLE 外围设备发布标准 HID over GATT 服务，安卓/iOS 原生识别，不装 App。
- **零第三方依赖**：只用 Windows 自带 WinRT 蓝牙 API，不需要 BthPS3、管理员权限或重启。
- **配对一次长期用**：报告描述符已定版，停止服务和关闭程序都不复位蓝牙，不破坏手机配对绑定。
- **鼠标手感可调**：方向键轻点精调、按住加速到 50 单位/帧；左右中键、滚轮、物理鼠标转发都支持。
- **按键可视化配置**：`crosshid.config.json` 可选配置，改完即时生效，不用重编译。
- **单文件分发**：约 55MB 自包含 exe，拷到 Win10/11 x64 直接跑，对方不用装 .NET。
- **托盘常驻**：最小化到托盘，右键菜单控制服务，关闭窗口统一停服断开。

*Three-in-one HID (keyboard / touch swipe / mouse) over standard BLE GATT. No app on the phone, no third-party driver, pair once and stay paired. Adjustable mouse acceleration, hotkey remapping via an optional JSON file, single-file distribution, and a system tray.*

---

## 快速开始 / Quick Start

### 1. 获取程序 / Get the app

从 [Releases](https://github.com/<your-username>/CrossHID/releases) 下载 `CrossHidKb.exe`（单文件版），双击运行。

Download `CrossHidKb.exe` from [Releases](https://github.com/<your-username>/CrossHID/releases) and double-click to run.

或者使用源码自行编译（见[编译章节](#编译-build-from-source)）。Or [build from source](#编译-build-from-source).

### 2. 启动服务 / Start the service

点 **启动服务**，日志出现这三行即正常：

Click **Start Service**. You should see these three lines in the log:

```
LE=True Peripheral=True
广播已启动 / Advertising started
HID 服务构建完成（键盘 ID1 + 触摸 ID2 + 鼠标 ID3）
```

若 `Peripheral=False`，说明蓝牙适配器不支持广播角色，换一个适配器。
If `Peripheral=False`, your Bluetooth adapter does not support the peripheral role — try another adapter.

### 3. 手机配对 / Pair your phone

手机打开蓝牙，搜索本机蓝牙名（如 `LENOVOG2`），配对连接。连上后状态栏变绿显示"已连接"。

On your phone, enable Bluetooth, find this PC's Bluetooth name (e.g. `LENOVOG2`) and pair. A green "Connected" status confirms success.

### 4. 进入控制 / Enter control

点 **进入控制**，默认打字模式。按 **F10** 循环切换模式，**F9** 或 **Esc** 退出。

Click **Enter Control** (starts in Typing mode). Press **F10** to cycle modes, **F9** or **Esc** to exit.

---

## 使用说明 / Usage

| 模式 / Mode | 操作 / Controls |
|---|---|
| **打字 / Typing** | 键盘正常输入，中英文由手机输入法处理。<br>Type normally; the phone's IME handles Chinese/English. |
| **刷视频 / Video** | **↑** 上一个视频，**↓** 下一个视频（触摸滑动手势）。<br>**Up** = previous video, **Down** = next video (touch swipe gesture). |
| **鼠标 / Mouse** | **方向键** 移动指针（按住加速）；**Z/X/C** 左/右/中键（按住保持）；**PgUp/PgDn** 滚轮上下。<br>**Arrows** = move pointer (hold to accelerate); **Z/X/C** = left/right/middle click (hold); **PgUp/PgDn** = scroll. |

**鼠标手感** / Mouse feel：方向键轻点 1 单位/帧，按住约 10 帧加速到 50 单位/帧，松开或换向立即重置，帧间隔 45ms。

Tap = 1 unit/frame; hold ~10 frames to reach 50 units/frame; release or reverse resets instantly. Frame interval 45 ms.

---

## 配置 / Configuration

点界面上的 **按键配置**（紫色按钮）可视化修改，保存后即时生效。配置写在 exe 同目录的 `crosshid.config.json`，是可选文件——不配置也能用默认值，只有改过设置才会生成。删掉它即恢复默认。

Click the purple **Key Config** button to remap keys and tune mouse speed. Settings live in an optional `crosshid.config.json` next to the exe; delete it to restore defaults.

可配置项 / Configurable：

- 模式切换键、进入/退出键、刷视频上下键 / Mode, enter, exit, video up/down keys
- 鼠标四向移动键、左/右/中键、滚轮键 / Mouse movement, buttons, wheel keys
- 鼠标速度：`StepMin` / `StepMax` / `AccelFrames` / `IntervalMs` / `WheelStep`
- 物理鼠标转发开关与灵敏度 / Physical mouse forwarding and sensitivity

键名写法：`F1`~`F24`、`A`~`Z`、`0`~`9`、`UP/DOWN/LEFT/RIGHT`、`PGUP/PGDN`、`ESC`、`SPACE`、`ENTER`、`CTRL`、`ALT`、`RCTRL`、`RALT` 等。

---

## 工作原理 / How It Works

PC 作为 BLE 外围设备（GATT Server），发布 HID Service `0x1812`，内含三个 Report：

The PC acts as a BLE peripheral (GATT server) exposing HID Service `0x1812` with three reports:

| Report ID | 类型 / Type | 用途 / Purpose |
|---|---|---|
| 1 | 8 字节标准键盘报告 / Boot keyboard | 打字 / Typing |
| 2 | Digitizer 绝对坐标（`Stylus + Physical + Tip Switch + In Range`）/ Touch | 模拟手指滑动，解决抖音不认键盘翻页 / Swipe gesture; short-video apps ignore keyboard paging but accept touch |
| 3 | Boot mouse（相对 X/Y + 按键 + 滚轮）/ Mouse | 键盘或物理鼠标控制指针 / Pointer control |

键盘和鼠标事件通过低级全局钩子（`WH_KEYBOARD_LL` / `WH_MOUSE_LL`）捕获，转换成对应 HID 报告后经 Notify 发给手机。

Keyboard and mouse events are captured by low-level global hooks (`WH_KEYBOARD_LL` / `WH_MOUSE_LL`), converted to HID reports, and sent via GATT Notify.

---

## 目录结构 / Project Structure

```
.
├── Program.cs          入口 / Entry point
├── MainForm.cs         界面 + 三模式状态机 + 滑动手势 + 鼠标加速 / UI, mode state machine, swipe, acceleration
├── HidKeyMap.cs        复合 HID 描述符 + 报告构造 + VK→HID 映射 / Descriptor, reports, key mapping
├── BleHidServer.cs     GATT HID 服务（0x1812）/ GATT HID service
├── KeyboardHook.cs     全局低级键盘钩子 / Low-level keyboard hook
├── MouseHook.cs        全局低级鼠标钩子 / Low-level mouse hook
├── AppConfig.cs        配置读取与按键解析 / Config loading and key parsing
├── ConfigForm.cs       可视化配置界面 / Config UI
├── CrossHidKb.csproj   .NET 10 工程文件 / Project file
├── app.ico             程序图标 / App icon
├── run.bat             快速启动脚本 / Quick launch script
└── tools/
    └── gen-icon.ps1    重新生成图标 / Regenerate icon
```

---

## 编译 / Build from Source

需要 .NET 10 SDK 和 Windows 10.0.19041.0 及以上 SDK 组件。
Requires .NET 10 SDK and Windows 10.0.19041.0+ SDK components.

```bash
# 普通版 / Framework-dependent
dotnet publish -c Release -o publish

# 单文件版（约 55MB，自包含 + 压缩）/ Single file (~55MB, self-contained + compressed)
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -o publish-single
```

重新生成图标 / Regenerate icon：PowerShell 执行 `tools/gen-icon.ps1`。

---

## 常见问题 / FAQ

**手机搜不到 / Phone can't find the PC**
点启动服务并确认日志显示广播已启动（BLE 广播约 60 秒超时，超时就停止再启动）；手机蓝牙开启。
Confirm "Advertising started" in the log (BLE advertising times out after ~60s — stop and restart). Make sure phone Bluetooth is on.

**能连上但打字没反应 / Connected but typing does nothing**
确认"已连接" + "进入中" + "打字模式"；部分手机需在蓝牙设置里把设备类型确认为键盘。
Check Connected + In Control + Typing mode. Some phones require confirming the device type as keyboard in Bluetooth settings.

**刷视频不生效 / Video swipe not working**
确认处于刷视频模式，按 ↓ 看状态栏"滑"计数是否 +1。计数涨但视频不动，说明机型对 HID 触摸识别有差异，可微调 `HidKeyMap.cs` 的 `TOUCH_Y_BOTTOM` / `TOUCH_Y_TOP` / `SWIPE_FRAMES` / `FRAME_DELAY_MS`。主要针对安卓，iOS 支持不同。
Check the swipe counter. If it increments but the video doesn't move, tune the touch constants in `HidKeyMap.cs`. Android is the primary target; iOS support varies.

**F9/F10 没反应 / Hotkeys don't respond**
点一下程序窗口获得焦点后再按，或 Alt+Tab 切到窗口。
Click the app window to give it focus first, or Alt+Tab to it.

---

## 许可 / License

[MIT](LICENSE) © 2026 venus

## 作者 / Author

venus · 617808324@qq.com

---

> 提示：上传前请替换两处占位——仓库地址 `<your-username>`（出现在 Releases 链接）和截图 `docs/screenshot.png`。
> Before publishing, replace two placeholders: the `<your-username>` in the Releases links and `docs/screenshot.png`.
