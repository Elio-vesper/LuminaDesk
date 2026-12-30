# Changelog / 更新日志

## v1.2.1 — Stability & responsiveness / 稳定性与流畅度

This maintenance release preserves the v1.2.0 desktop, Dock, Dynamic Island, themes, clocks, and filmstrip features. It focuses on responsiveness, recovery, and avoiding redundant work.

本次维护版本保留 v1.2.0 的桌面、Dock、灵动岛、主题、时钟和胶片功能，重点改善响应速度、故障恢复与重复工作。

### Dock / 应用切换与启动
- Isolate native launches and activation in bounded STA workers; coalesce repeated requests for the same target and report the outcome instead of blocking the UI. Remove input-queue attachment and synthetic keystrokes from the focus path.
- Stable icon order while switching applications, persistent app-name hover labels, localized activation feedback, and full-value Dock update deduplication (including names and icons).
- WeChat-specific restoration checks now confirm the actual target window, visibility, foreground and message-queue responsiveness. A responsive queue does not guarantee the app has painted its content.

- 将原生启动/激活放到有并发上限的 STA 工作线程，合并同目标的重复请求，避免阻塞界面；移除切换过程中输入队列绑定及模拟按键。
- 来回切换应用时保持图标排列；悬停始终显示应用名称；启动反馈局部更新，Dock 状态按完整值去重（包括名称和图标）。
- 针对微信恢复窗口额外检查目标、可见性、前台状态和消息队列响应；消息队列正常不代表应用内部已完成绘制。

### Startup & recovery / 自启动及恢复
- A verified, per-user, least-privilege logon task replaces legacy registration paths. Migration verifies the new executable/task before removing recognized legacy entries. Helpers are time-bounded; failures are reported rather than treated as successful registration.
- Native taskbar or desktop-icon hiding is gated on ready replacement surfaces. Recovery records are scoped to the current session/process/run and its own changed windows.
- Watchdog health probes cover both UI loops, with scoped native-shell restoration on persistent unresponsiveness or process exit and existing crash-loop protection.

- 使用经读回验证的当前用户、最小权限登录启动任务；迁移时先验证新路径，再清理已识别的旧启动项；辅助命令有超时限制并保留实际错误反馈。
- 只有替代界面就绪后才隐藏原生任务栏或桌面图标；恢复记录限定本次会话、进程及运行标识，只恢复本程序实际改变的窗口。
- 守护进程探测两条 UI 循环的健康状态，在持续无响应或进程退出时尝试范围受控的原生桌面恢复，并保留崩溃循环保护。

### Filmstrip & desktop / 动态胶片与桌面
- Use compositor transforms, display-paced animation and a monotonic-clock fallback while WebView2 throttles inactive rendering. Ordinary window coverage keeps the animation timeline moving; manual, session-lock and optional fullscreen pauses remain.
- Changing filmstrip speed preserves both tracks' phase without rebuilding the photo DOM. Folder-watch bursts are coalesced; unchanged file contents reuse hashes, changed paths are invalidated, and explicit sync fully rechecks content. Stale/failed scans no longer overwrite a newer selection or surface as unhandled worker failures.
- Folder navigation rejects obsolete async responses after switching or closing. Preview refreshes follow source changes rather than layout coordinates, and creating a desktop item refreshes relevant previews/collections. Completed WebView requests clear their timeout timers.
- Valid settings are backed up on atomic writes. Damaged, empty or non-object JSON is not copied over the last valid backup; malformed input is preserved when possible, and the last valid backup is restored when available.

- 使用 GPU 合成变换、显示器节奏动画以及 WebView2 后台节流时的单调时钟接管；普通窗口遮挡时动画时间线继续，仍支持手动暂停、锁屏暂停和可选的全屏暂停。
- 调节胶片速度不重建照片 DOM，并保持两条轨道的位置连续；目录监控合并短时间内的多次通知，未变化文件复用内容哈希、事件涉及文件失效重算、显式同步全量重算；防止过时/失败扫描覆盖新目录或造成线程池未处理异常。
- 文件夹切换或关闭后丢弃迟到结果；预览只随实际来源变动刷新，不因拖动布局而反复扫描，创建桌面文件后刷新相关预览/合集；收到 WebView 回包后及时清理超时计时器。
- 配置采用原子保存与有效备份；遇到损坏、空文件或非对象 JSON 时优先恢复有效备份，并尽量保留损坏文件，避免以坏配置覆盖好备份。

### Validation & limitations / 验证与边界
- Windows CI covers frontend and .NET host regression tests and builds both x64 framework-dependent distributions.
- Actual displayed frame rate, CPU/GPU usage and app-launch latency depend on device, display, driver, WebView2 and other applications. A 240 Hz scheduling rate is not a guarantee of 240 displayed FPS.
- Automated recovery and registration tests do not establish that every machine will cold-start or remain stable indefinitely. A real logon/cold-start test and extended stability testing of this release candidate are still pending; app hangs outside LuminaDesk may still occur.

- Windows CI 执行前端和 .NET 宿主回归测试，并构建两种 x64 框架依赖发行包。
- 实际显示帧率、CPU/GPU 占用和应用启动延迟受硬件、显示器、驱动、WebView2 及其他应用影响；240 Hz 调度频率不等于保证实际显示 240 FPS。
- 自动化恢复及启动项测试不能证明所有电脑冷启动或长期运行都稳定。本版本候选仍须实机冷启动与长时间稳定验证；第三方应用自身卡死仍有可能。
