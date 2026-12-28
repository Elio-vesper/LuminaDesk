# LuminaDesk

**A standalone, open-source macOS-inspired Modular Desktop UI & Dynamic Island for Windows 11 — zero third-party shell dependencies.**

一款完全独立、开源的 Windows 11 极简模块化桌面 UI 与灵动岛套件（零第三方桌面软件依赖，不依赖 Seelen UI）。

---

## Features / 核心特性

### 1. Customizable Dynamic Island (Time · Dot · Wi-Fi & Bluetooth) / 自定义灵动岛
- **Symmetric 3-Zone Wide Capsule**: Live tabular `HH:MM` clock on the left, iconic status/lens dot in the center, and live Windows Wi-Fi & Bluetooth indicators on the right — zero cluttered top menu bar.
- **Standalone Control Center App (`LuminaDesk 控制中心`)**: Clicking `⚙️` opens a full native macOS-style desktop settings window (5 clean sections: Dynamic Island, Desktop Modules, Floating Dock, Notifications, Background Apps) rather than cramming settings inside the narrow capsule dropdown.
- **4 Optical Materials & Custom Tint**: Obsidian Ceramic (`黑曜陶瓷`), Smoked Acrylic (`烟熏磨砂`), Frosted Pearl (`珍珠毛玻璃`), and Crystal Clear (`晶莹高透`), plus curated swatches, inline HSL/Hex custom tint, opacity slider, and automatic WCAG luminance contrast switching.
- **Dual-Slider Proportional Scaling (`大小 + 长短联动`)**:
  - **Overall Scale (`85%–140%`)**: Proportionally scales the idle capsule, incoming notification alert banner (card width, avatar, typography, padding), and expanded drawer together.
  - **Idle Capsule Length (`80%–180%`)**: Stretches only the resting capsule width; widening past `132%` surfaces the live playing song title.
- **Real-Time Notifications & User-Selectable Apps**: Reads Windows 11 `wpndatabase.db` in read-only mode (no DLL injection, no admin rights), supports **Windows Phone Link** for full WeChat/QQ chat text, auto-discovers installed Windows notification apps, and provides in-drawer search + one-click primary app selection.
- **Background Running Apps & Media Controls (SMTC)**: Curated running apps + tray-minimized desktop app wake-up, user pin/unpin (`★`), smart category toggles (`Chat & AI`, `Music & Video`, `Games & Launchers`), and native Play/Pause/Prev/Next controls.
- **Fullscreen Awareness**: Automatically hides over fullscreen videos and games while optionally letting incoming alerts pop out without stealing keyboard focus.

### 2. Transparent, Freely Draggable & Resizable Bento Desktop / 纯粹透明自由排版桌面
- Places a pure-transparent, borderless Bento layer cleanly behind normal windows over your desktop wallpaper (persisting smoothly through `Win+D`), with **direct drag-to-move** and **corner drag-to-resize** on every widget:
  - **Transparent Clock Card (`透明时钟`)**
  - **Transparent Monthly Calendar Card (`透明月历`)**
  - **Transparent Expandable Large Folder Cards (`透明大文件夹`)**: Supports **both** live-linked real Windows folders (with subfolder browsing, search, and crisp macOS blue folder & **blue zipper archive icons** for `.zip` / `.7z` / `.rar` / `.tar` / `.gz`) **and** custom App Shortcut Groups — managed cleanly from the Control Center without desktop corner clutter!

### 3. macOS-Style Auto-Hide Floating Dock with Start & Power Menu / 独立底部 Dock 与开始电源菜单
- **Start & Power Popover (`开始与电源`)**: Far-left Start orb opens a sleek frosted popover with quick pinned apps, native Windows Start Menu, Control Center, Task Manager, and **Lock / Sleep / Restart / Shut Down** (with 2-step safety confirmation for Restart & Shut Down).
- **Full Pinned-App Manager in Settings**: Search installed Windows apps, browse any local `.exe`, reorder, or unpin right inside **Control Center -> Bottom Dock**, plus smooth spring hover magnification and right-click pin/unpin.
- **Guaranteed Reversible Native Shell Integration**: Native Windows Taskbar hiding is opt-in inside **Control Center -> Desktop Modules** and automatically restores on normal exit, crash, session end, tray menu, or via `scripts/restore-windows-shell.ps1`.

### 4. Full Bilingual Localization / 全套中英双语
- Auto-detects Windows display language on first launch and supports live switching between **简体中文** and **English** across the Dynamic Island, Desktop Canvas, Dock, and Windows System Tray.

---

## Quick Start / 快速开始

### Requirements / 运行环境
- Windows 11 x64 (or Windows 10 `19041+`)
- Microsoft Edge WebView2 Runtime (pre-installed on Windows 11)
- .NET 8 Desktop Runtime (for framework-dependent builds)

### Build From Source / 从源码构建

```powershell
# 1. Run frontend tests & build static UI bundles
node --test ui/tests/*.test.mjs
node ui/build.mjs

# 2. Run C# native host tests
dotnet test host-tests/LuminaDesk.Tests.csproj

# 3. Publish single-file executable
dotnet publish host/LuminaDesk.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64
```

### Optional Helper Scripts / 可选辅助脚本
- `scripts/configure-banners.ps1` / `scripts/restore-banners.ps1`: Reversibly hides duplicate Windows bottom-right toast banners for your selected primary notification apps while keeping Action Center & Dynamic Island active.
- `scripts/apply-blue-archive-icons.ps1` (`-Restore` to undo): Applies matching macOS-style blue zipper icons to `.zip`, `.7z`, `.rar`, `.tar`, and `.gz` files in Windows Explorer.
- `scripts/restore-windows-shell.ps1`: Emergency one-click restoration of native Windows Taskbar and Desktop Icons.

---

## Privacy & Safety / 隐私与安全
- 100% local offline execution — zero telemetry, zero external network requests.
- Recent notification history stays strictly in memory (up to 5 items) and is never written to disk.
- Zero memory injection or modification of chat clients (WeChat/QQ).

## License

MIT License — see [LICENSE](LICENSE).
