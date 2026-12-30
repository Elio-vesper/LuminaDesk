# LuminaDesk

**A standalone, open-source macOS-inspired 3D Modular Desktop UI, Dynamic Island, Floating Dock, and 35mm Filmstrip Backdrop suite for Windows 11 — zero third-party shell dependencies.**

一款完全独立、开源的 Windows 11 立体模块化桌面 UI、灵动岛、悬浮 Dock 与 35mm 动态胶片壁纸套件（零第三方桌面软件依赖，不依赖 Seelen UI）。

---

## What's New in v1.2.1 / v1.2.1 更新

- **Responsive Dock / Dock 更流畅**: Bounded off-UI native activation, duplicate-request coalescing, stable icon order and app-name hover labels, and stronger WeChat restore checks.
- **Safer startup & recovery / 更可靠的自启动与恢复**: Verified least-privilege per-user logon registration, ready-surface checks, scoped native-shell recovery and watchdog probes for both UI loops.
- **Continuous filmstrip / 连续动态胶片**: Display-paced compositor motion with a monotonic-clock fallback during inactive rendering; speed changes preserve both tracks' positions. Watched-folder scans coalesce and reuse unchanged file hashes.
- **Less unnecessary work / 减少重复工作**: Ignore late navigation results, avoid scanning previews when only layout changes, deduplicate complete Dock updates, and clear finished request timers.
- **Settings recovery / 配置恢复**: Atomic writes and validated backups, with recovery from malformed settings without overwriting the last good backup.

See [CHANGELOG.md](CHANGELOG.md) for detailed bilingual notes and test limitations. Actual displayed frame rate and resource use depend on the device; real cold-start and extended stability tests of this candidate remain pending.

## v1.2.0 Feature Highlights / v1.2.0 功能概览

- **Native Windows 11 24H2+/26H2 `Progman`/`WorkerW` Desktop Embedding**: Embeds the desktop canvas directly into the OS desktop shell tree (layered `WS_CHILD` on Raised Desktop, with legacy `WorkerW` fallback) so `Win+D` / Show Desktop moves as one atomic DWM layer to reduce native-wallpaper flashes.
- **Isolated Desktop UI & continuous high-refresh filmstrip**: The `Progman`-attached desktop canvas runs on a separate STA thread. Filmstrip tracks use GPU-composited transforms paced by the display's animation frames, with a monotonic wall-clock timer fallback when WebView2 throttles inactive rendering; ordinary window coverage does not pause the animation timeline. Manual pause, optional fullscreen pause, and session-lock pause remain available. Actual FPS and power use depend on hardware and visibility. Application activation is isolated from the UI.
- **35mm Dynamic Filmstrip Backdrop & 4 Bright Daylight Atmospheres**: Animated dual-track 35mm filmstrip (`A/B/C/D` styles, watch-folder auto-sync, pure-CSS sprockets) paired with 4 bright daylight atmospheres (`Sky Azure`, `Mint Prism`, `Sakura Peach`, `Matcha Sunbeam`) and 4 cinematic dark atmospheres.
- **8 Bespoke Clock Styles, Independent Typography & Live Counter**: 4 bright medallion/hero clocks + 4 editorial clocks, independent global UI font & clock font selection, and an optional live days/HH:MM:SS relationship or milestone counter.
- **Desktop Productivity Upgrades**: Layout lock & one-click reset, right-click desktop menu to create new folders and valid Office/Text files (`.docx`, `.xlsx`, `.pptx`, `.txt`), native Windows OLE `CF_HDROP` file drag-and-drop directly into chat/browser windows with macOS-style Dock spring-loading, and left-click close / force-quit actions in both Dock and Dynamic Island.
- **Fast Boot & Watchdog Supervisor**: Zero-WebView2 `--watchdog` supervisor with crash-loop protection. The launch-at-login switch creates one verified, least-privilege logon task per Windows user; the legacy installer now uses this same path, without elevation.

---

## Features / 核心特性

### 1. Customizable Dynamic Island (Time · Music · Dot · Interactive Wi-Fi & Bluetooth) / 自定义灵动岛
- **Interactive 3-Zone Wide Capsule**: Live tabular `HH:MM` clock + playing track indicator on the left (native SMTC + NetEase Cloud Music fallback), iconic status dot in the center, and **clickable Wi-Fi & Bluetooth toggles** on the right (plus a 2-pill Quick Connectivity strip inside the drawer; right-click or `›` opens Windows connectivity settings).
- **Standalone Control Center App (`LuminaDesk 控制中心`)**: Clicking `⚙️` opens a full native desktop settings window (Dynamic Island, Desktop Modules, Floating Dock, Notifications, Background Apps).
- **4 Optical Materials & Custom Tint**: Obsidian Ceramic (`黑曜陶瓷`), Smoked Acrylic (`烟熏磨砂`), Frosted Pearl (`珍珠毛玻璃`), and Crystal Clear (`晶莹高透`), plus curated swatches, inline HSL/Hex tint, opacity slider, and automatic WCAG contrast switching.
- **Dual-Slider Proportional Scaling (`大小 + 长短联动`)**:
  - **Overall Scale (`85%–140%`)**: Proportionally scales the idle capsule, notification alert banner, and expanded drawer together.
  - **Idle Capsule Length (`80%–180%`)**: Stretches the resting capsule width; widening past `132%` displays the currently playing track title.
- **Real-Time Notifications & User-Selectable Apps**: Reads Windows 11 `wpndatabase.db` in read-only mode (no DLL injection, no admin rights), supports **Windows Phone Link** for full WeChat/QQ message text, auto-discovers installed notification apps, and supports one-click primary app selection.
- **Background Running Apps, Safe Tray Wake & Left-Click Close**: Curated running apps + tray-minimized desktop app wake-up (safe per-app strategies for WeChat, QQ, Steam, ChatGPT MSIX AUMID, NetEase Cloud Music, Bilibili), one-click close or force-quit, pin/unpin (`★`), and SMTC media playback controls.
- **Fullscreen Awareness**: Automatically hides over fullscreen videos and games while optionally allowing incoming alerts to pop out without stealing keyboard focus (`WS_EX_NOACTIVATE` + click-through).

### 2. 3D Spatial Modular Desktop & 35mm Filmstrip Backdrop / 立体感模块化桌面与动态胶片背景
- **Native Shell Embedding (`Progman`/`WorkerW`)**: Persists smoothly through `Win+D` to reduce native-desktop flicker; supports **layout lock**, **one-click layout reset**, and **direct drag-to-move / corner drag-to-resize** when unlocked:
  - **Center 3D Clock & Live Counter (`正中立体时钟`)**: 8 curated styles (4 bright daylight + 4 cinematic), independent clock typography, date pill, and optional milestone/relationship counter.
  - **Top-Left Anniversary Calendar (`左上角纪念日日历`)**: Click any date or `+` to record anniversaries, birthdays, exams, and key dates (annual repeat + live day countdowns).
  - **Bottom-Left Smart Desktop Collections (`左下角三枚桌面文档汇总`)**: Auto-synced **Desktop Folders (`文件夹汇总`)**, **Word Docs (`Word 汇总`)**, and **PDF Docs (`PDF 汇总`)** with native OLE file drag-and-drop onto any Windows app.
  - **Top-Right Favorite Apps (`右上角常用应用`)**: Direct 1-click 3×2 launcher that focuses already-running instances before launching new ones.
  - **Bottom-Right All Apps Hub (`右下角应用汇总`)**: Instant-open cached Launchpad modal listing installed PC applications.
  - **Right-Click Desktop Menu**: Instantly create a new **Folder**, **Word (`.docx`)**, **Excel (`.xlsx`)**, **PowerPoint (`.pptx`)**, or **Text (`.txt`)** file, lock/reset layout, or manage filmstrip photos.

### 3. macOS-Style Auto-Hide Floating Dock with Start & Power Menu / 独立底部 Dock 与开始电源菜单
- **Start & Power Popover (`开始与电源`)**: Far-left Start orb opens a frosted popover with pinned quick apps, native Windows Start Menu, Control Center, Task Manager, and **Lock / Sleep / Restart / Shut Down** (2-step safety confirmation for Restart & Shut Down).
- **Direct App Management**: Left-click running-app close badges, right-click per-app menu (Switch/Open, Pin/Unpin, Close Window, Force Quit), Dock spring-loading during file drag, and full pinned-app ordering in Control Center.
- **Reversible Native Shell Integration**: Native Windows Taskbar & desktop icon hiding are opt-in. LuminaDesk attempts scoped restoration on normal exit, crash/unresponsiveness (`--watchdog`), session end or via its tray menu; manual recovery is available in `scripts/restore-windows-shell.ps1`.

### 4. Full Bilingual Localization / 全套中英双语
- Auto-detects Windows display language on first launch and supports live switching between **简体中文** and **English** across all 4 surfaces and the system tray.

---

## Quick Start / 快速开始

### Requirements / 运行环境
- Windows 11 x64 (`22H2` / `23H2` / `24H2` / `26H2`) or Windows 10 `19041+`
- Microsoft Edge WebView2 Runtime (pre-installed on Windows 11)
- .NET 8 Desktop Runtime x64 (required for both release packages)

### Download Prebuilt Release / 直接下载使用
Download the latest release from [GitHub Releases](https://github.com/Elio-vesper/LuminaDesk/releases):
- **`LuminaDesk-v1.2.1-win-x64.zip` (Recommended / 推荐)**: Unpacked fast-boot package (avoids single-file self-extraction overhead, includes `scripts/`). Extract to e.g. `D:\Apps\LuminaDesk\` and run `LuminaDesk.exe`.
- **`LuminaDesk-v1.2.1-singlefile-win-x64.exe`**: Framework-dependent single-file executable for quick tryout (also requires .NET 8 Desktop Runtime). Keep the recommended ZIP when using optional helper scripts.

### Build From Source / 从源码构建

```powershell
# 1. Run frontend tests & build static UI bundles
node --test ui/tests/*.test.mjs
node ui/build.mjs

# 2. Run C# native host tests
dotnet test host-tests/LuminaDesk.Tests.csproj -c Release

# 3. Publish unpacked fast-boot release (recommended)
dotnet publish host/LuminaDesk.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64-fastboot

# 4. Or publish single-file executable
dotnet publish host/LuminaDesk.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64-singlefile
```

### Optional Helper Scripts / 可选辅助脚本
- `scripts/Enable-HighPriorityBoot.cmd` / `scripts/install-elevated-boot.ps1`: Compatibility launchers for the same current-user task as Settings. Extract the complete ZIP, then use the switch in Settings (recommended). The scripts resolve the executable from the parent of `scripts/` and do not request administrator rights or change Explorer policies. Upgrade migration removes recognized old Run, Startup shortcut and scheduled-task entries only after verifying the new task. If Windows denies removal of an old elevated task, review `LuminaDesk_InstantBoot` in Task Scheduler; no success is claimed for partial changes. Previously changed global Explorer delay values are not guessed or overwritten.
- `scripts/configure-banners.ps1` / `scripts/restore-banners.ps1`: Reversibly hides duplicate Windows bottom-right toast banners for selected primary notification apps while keeping Action Center & Dynamic Island active.
- `scripts/apply-blue-archive-icons.ps1` (`-Restore` to undo): Applies matching macOS-style blue zipper icons to `.zip`, `.7z`, `.rar`, `.tar`, and `.gz` files in Windows Explorer.
- `scripts/restore-windows-shell.ps1`: Emergency one-click restoration of native Windows Taskbar and Desktop Icons.

---

## Privacy & Safety / 隐私与安全
- 100% local offline execution — zero telemetry, zero external network requests.
- Recent notification history stays strictly in memory (up to 5 items) and is never written to disk.
- Zero memory injection or modification of chat clients (WeChat/QQ).
- Native desktop embedding cleanly detaches from `Progman`/`WorkerW` on shutdown and never calls `SPI_SETDESKWALLPAPER` on Win11 24H2+.

## License

MIT License — see [LICENSE](LICENSE).
