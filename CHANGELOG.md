# 北邮校园跑模拟器 · 更新日志

[English](#english) · [发布流程](RELEASING.md) · [Release process](RELEASING.md#english)

## [v1.0.8](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.8) · 2027-01-02

- 四个跑区的示意图新增周边建筑、道路和运动设施轮廓。图形仅供参考，跑步路线和定位参数保持不变。
- 使用说明只保留“怎么用”和“首次配置”两页，按实际操作顺序介绍预览、模拟、微信刷新和恢复定位。暂停、继续和结束跑步均由用户在微信里手动操作。用紫色标出关键操作，说明微信刷新可能打断打字、输入法选字或鼠标拖动。补充反作弊规则与兼容更新说明。
- 修复高缩放下帮助标签文字重叠的问题。移除帮助窗口的“一键配置”和“复制本页”按钮，主窗口仍可配置，正文可选中后按 Ctrl+C 复制。
- 通过 Windows 安装向导安装的 v1.0.0 至 v1.0.7 均可直接升级到 v1.0.8。升级前请停止模拟，确认定位恢复并退出程序。

## [v1.0.7](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.7) · 2026-12-31

- 修复调高 Windows 显示缩放比例后，主窗口六项指标的文字可能被截断的问题。每排按内容的实际高度分配空间，保留原字号和两排三列的布局。
- 窗口高度不够时，可向下滚动查看其余内容。
- 通过 Windows 安装向导安装的 v1.0.0 至 v1.0.6 均可直接升级到 v1.0.7。先结束模拟，确认定位恢复并退出程序。升级沿用原目录和安装范围，保留用户文件、快捷方式和个人设置。

## [v1.0.6](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.6) · 2026-12-31

- 主窗口、配置窗口和使用说明改用炭灰色背景（`#1E1E1E`）和圆角面板，保留大号白色说明文字。
- 按钮改为胶囊形。**开始模拟** 等主要按钮采用紫底（`#4E3282`）白字，次要按钮采用浅紫底深色字。
- 跑区锁定、自动刷新和启停方式不变。点 **开始模拟** 后，在微信小程序里自行点 **开始乐跑**，模拟器识别到跑步页后自动刷新。回到模拟器，点同一主按钮 **停止并恢复定位**，即可停止刷新和模拟，恢复 Windows 定位。
- 通过 Windows 安装向导安装的 v1.0.0 至 v1.0.5 均可直接升级到 v1.0.6。先结束模拟，确认定位恢复并退出程序。升级沿用原目录和安装范围，保留用户文件、快捷方式和个人设置。

## [v1.0.5](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.5) · 2026-12-31

- 主窗口、程序内的配置窗口和使用说明统一使用暗紫色界面。放大加粗说明文字，启用的按钮使用深色字，跑步时跑区框显示锁图标和“已锁定”。
- 四个跑区的左侧预览都改用矢量跑道示意图。海南滨海体育场移除了旧截图和过时的黑色检测点标记。各跑区的路线和跑动方向保持不变。
- 示意图统一上北下南，配有 **25 米** 比例尺和图形图例。四处跑道颜色一致，**蓝线** 表示跑步路线，**粉色圆点** 表示当前模拟位置。
- 点 **开始模拟** 后，在微信小程序里自行点 **开始乐跑**。模拟器会等待跑步页出现并自动定时刷新。若无法自动绑定小房子图标，按提示把鼠标停在小程序左上角的图标上约 5 秒即可。
- 再点同一主按钮 **停止并恢复定位**，即可一起停止刷新和模拟，恢复 Windows 定位。自动暂停后，原开关变为 **继续模拟**，主按钮仍可直接停止。模拟器不会替你在微信里继续、结束或提交。路线预览也用同一按钮开始和停止。
- 通过 Windows 安装向导安装的 v1.0.0 至 v1.0.4 均可直接升级到 v1.0.5。先结束模拟，确认定位恢复并退出程序。升级沿用原目录和安装范围，保留用户文件、快捷方式和个人设置。

## [v1.0.4](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.4) · 2026-12-31

- 主窗口右侧面板顶部可切换海南滨海体育场、沙河运动场、西土城运动场和海南游泳馆旁田径场。新增三处采用参考公开地图绘制的近似跑道和示意图。请先结束当前模拟或预览，并在小程序里自行选择对应跑区。
- 新增可选的 **自动暂停**。每轮在估算里程 5.01 至 5.89 公里之间随机选定识别起点。只有连续两次从同一微信「BUPT智慧体育」窗口读到 **公里数大于 5.00 且小于 6.00**、全部点位已打卡，才暂停模拟和刷新，并尝试一次长按小程序的暂停按钮、核对结果。无法确认时请手动核对。
- 漏点时用红字提示点号和距离，请在小程序中手动暂停再继续。模拟器不会按估算里程暂停，也不会自动补卡、继续跑步、结束或提交。点 **继续模拟** 只恢复模拟器，本轮不再自动暂停。
- 通过 Windows 安装向导安装的 v1.0.0 至 v1.0.3 均可直接升级到 v1.0.4。先结束模拟，确认定位恢复并退出程序。升级沿用原目录和安装范围，保留用户文件、快捷方式和个人设置。
- 修复从旧版升级后再卸载时，部分未修改的快捷方式可能残留的问题。卸载仍会保留用户改动过的快捷方式。

## [v1.0.3](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.3) · 2026-12-22

- **一键配置** 和 **高级设置** 共用地址、账号和连接状态。窗口区分 Windows 里的 HTTP 入口与实际登录的 HTTPS 地址，手动选择会在验证后保存。
- 首次开启门户时自动核对证书并使用安全连接。修复证书提示页跳转导致的连接失败，移除手动证书操作。服务启动时会短暂等待，失败后可以重新检测。
- 补齐 WebDriver 离线依赖。安装组件后重新检测，仅在 Windows 要求时提示重启。路线预览不再等待系统定位或提示刷新小程序。
- 从 v1.0.2 升级时可确认原地安装，保留原目录、快捷方式和个人设置。首次启动时只在旧版专用目录中清理与 Windows 本机门户公有证书完全匹配的副本。其他文件保留，目录空了才移除。同步更新窗口提示和使用说明。

## [v1.0.2](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.2) · 2026-12-21

- 主窗口新增**一键配置**。门户已开启时，自动查找本机 HTTPS 地址并核对证书，验证账号后直接保存。设置时不会开始模拟。
- 缺少组件时只使用内置的匹配离线包。确认重启后，下次登录会自动打开一次配置窗口。首次开启设备门户和设置账号仍在 Windows 中完成。
- 可自行勾选**在这台电脑上记住密码**，默认关闭。保存的密码由当前 Windows 账户保护。门户证书变化时需重新核对并登录。
- 重写使用说明，把“开始采样”改为**点击「开始乐跑」后点这里**，区分暂停刷新和结束模拟。修正首次发送位置时的接口选择与回读。
- 每次打开主窗口都在后台检查一次正式版。确认提示后才打开下载链接，不会自动安装。
- 修复 Windows 安装向导在目标文件夹尚未创建时可能提示“无法解析安装路径”的问题。

## [v1.0.1](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.1) · 2026-12-20

- 程序启动时每天最多检查一次新版本。发现新版后会先询问，确认后才在浏览器中打开下载链接。
- 手动检查和下载链接已改用更名后的 `BUPT-Campus-Running-Simulator` 仓库。

## [v1.0.0](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.0) · 2026-12-20 · 首个正式版

早先我陆续写了几个小工具自用。那会儿算是我的“蛮荒时期”，哪里不顺手就改哪里，既没用 Git 管理版本，也没记更新日志。

为了把这些小工具长期保存下来，也方便以后继续维护，我把 **v1.0.0** 定为北邮校园跑模拟器的第一个正式版。从这一版起，我用 Git 记录代码改动，并为每个版本写更新日志。

提供滨海体育场跑道路线、Windows 设备门户配置教程，以及适用于部分 Windows x64 系统的离线组件。

---

## English

**BUPT Campus Running Simulator · Changelog**

### [v1.0.8](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.8) · 2027-01-02

- All four course diagrams now show the surrounding buildings, roads and sports facilities for orientation. The routes and location settings are unchanged.
- Help now has two tabs, How to use and First-time setup. They cover route previews, simulation, WeChat refreshes and restoring location. Use WeChat to pause, resume or end a run manually. Purple highlights call out key steps and explain how WeChat refreshes can interrupt typing, text composition or dragging. Help also covers anti-cheating checks and compatibility updates.
- Fixed overlapping Help tabs at high display scales. Removed the setup and copy-page buttons from Help. Open setup from the main window or select text in Help and press Ctrl+C to copy it.
- The Windows setup wizard can upgrade v1.0.0 through v1.0.7 directly to v1.0.8. Stop the simulation, confirm that normal location has returned and quit the app before upgrading.

### [v1.0.7](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.7) · 2026-12-31

- Fixed clipped text in the six metrics on the main window at higher Windows display scales. Each row now fits the measured height of its contents. The metrics keep their original font sizes and stay in two rows of three.
- If the window is too short, scroll down to see the remaining content.
- The Windows setup wizard can upgrade v1.0.0 through v1.0.6 directly to v1.0.7. End the simulation, confirm that normal location has returned and quit the app. Setup keeps your installation folder and scope, files, shortcuts and preferences.

### [v1.0.6](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.6) · 2026-12-31

- The main window, setup dialog and help now use a charcoal background (`#1E1E1E`) and rounded panels. Instructions remain in large white text.
- Buttons are now pill-shaped. Primary buttons such as **开始模拟** (Start simulation) use white text on purple (`#4E3282`). Secondary buttons use dark text on light purple.
- Course locking, automatic refreshes and the start/stop controls work as before. Click **开始模拟**, then click **开始乐跑** (Start run) yourself in WeChat. The simulator starts refreshing when it detects the running page. Back in the simulator, click the same main button, now labeled **停止并恢复定位**, to stop refreshes and simulation and restore Windows location.
- The Windows setup wizard can upgrade v1.0.0 through v1.0.5 directly to v1.0.6. End the simulation, confirm that normal location has returned and quit the app. Setup keeps your installation folder and scope, files, shortcuts and preferences.

### [v1.0.5](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.5) · 2026-12-31

- The main window, configuration dialog and help use a dark purple theme. Larger, bold labels and dark text on enabled buttons improve contrast. A lock icon marks the course selector during a run.
- The left panel now shows a vector track diagram for each of the four courses. The Binhai Stadium diagram replaces the old screenshot and removes the outdated black checkpoint markers. All four routes and running directions stay the same.
- Each diagram has north at the top, south at the bottom, a **25 m** scale bar and a graphical legend. All tracks use the same color. The **blue line** marks the route and the **pink dot** shows your current simulated position.
- Click **开始模拟** (Start simulation), then click **开始乐跑** (Start run) yourself in WeChat. The simulator waits for the running page and starts periodic refreshes automatically. If prompted, hover over the home icon at the upper left of the mini program for about five seconds.
- Click the same main button, now labeled **停止并恢复定位**, to stop refreshes and simulation and restore Windows location. After an automatic pause, the auto-pause toggle becomes **继续模拟** (Resume simulation). The main button still lets you stop immediately. The simulator never resumes, ends or submits a run in WeChat. Route preview also uses one button to start and stop.
- The Windows setup wizard can upgrade v1.0.0 through v1.0.4 directly to v1.0.5. End the simulation, confirm that normal location has returned and quit the app. Setup keeps your installation folder and scope, files, shortcuts and preferences.

### [v1.0.4](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.4) · 2026-12-31

- Choose Binhai Stadium in Hainan, Shahe, Xitucheng or the track beside the swimming pool in Hainan from the top of the right-hand panel. The three additional tracks and diagrams are approximations based on public maps. Stop the current simulation or preview before switching, and select the same course in the mini program yourself.
- Added optional **auto-pause**. In each session the simulator starts checking WeChat at a random estimated distance between 5.01 and 5.89 km. Two consecutive readings from the same **BUPT智慧体育** window must both show **more than 5.00 km and less than 6.00 km** and confirm all checkpoints. The simulator then pauses movement and refreshes, tries once to hold the pause button and checks the result. If unconfirmed, check WeChat manually.
- A red warning shows missing checkpoint numbers and distances. Pause and resume manually in the mini program. The estimate alone never triggers a pause. The simulator never checks in for you or resumes, finishes or submits a run in WeChat. **继续模拟** resumes just the simulator, without another automatic pause in that session.
- The Windows setup wizard can upgrade v1.0.0 through v1.0.3 directly to v1.0.4. End the simulation, confirm that normal location has returned and quit the app. Setup keeps your installation folder and scope, files, shortcuts and preferences.
- Fixed an issue where uninstalling after an upgrade could leave unchanged shortcuts behind. The uninstaller still keeps shortcuts you modified.

### [v1.0.3](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.3) · 2026-12-22

- Quick setup and advanced settings share one address, account and connection state. The window distinguishes the HTTP entry shown in Windows from the HTTPS sign-in address and saves verified manual choices.
- Setup checks certificates automatically and chooses HTTPS when Device Portal shows its first-use security page. Removed manual certificate controls. A bounded wait handles service startup, with a retry option.
- Bundled the missing WebDriver dependency for offline setup. The app checks the result and asks for a restart only when Windows requires one. Route preview no longer waits for location readings or prompts mini program refreshes.
- Confirm an in-place upgrade from v1.0.2 to keep the installation folder, shortcuts and preferences. At first launch, the app removes only exact copies of Windows-managed loopback portal certificates from its old export folder. Other files stay in place, and the folder is removed only if empty. Updated the in-app help and usage guides.

### [v1.0.2](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.2) · 2026-12-21

- **Quick setup** detects the local HTTPS address, verifies the certificate and saves the settings after a successful sign-in. Setup leaves location output off.
- Missing components use the compatible bundled package only. If you confirm a restart, setup opens once at the next sign-in. Enable Device Portal and set its credentials in Windows.
- Remembering the password is optional and off by default. Windows protects it under the current account. A changed certificate requires a fresh sign-in.
- The new guide and controls tell you when to refresh the mini program and how to stop location output. Fixed endpoint selection and verification for the first point.
- The main window checks for stable updates every time it opens. Confirm the prompt to open the download in your browser. Installation remains manual.
- Fixed a Windows installer error when the selected destination folder did not yet exist.

### [v1.0.1](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.1) · 2026-12-20

- The app checks for updates at startup at most once a day. When a newer version is available, it asks before opening the download link in your browser.
- Manual checks and downloads now point to the renamed `BUPT-Campus-Running-Simulator` repository.

### [v1.0.0](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/tag/v1.0.0) · 2026-12-20 · First official release

I think of those early days as my “Wild West” phase. I wrote a few small tools for myself and tweaked them as I went. I didn’t use Git or keep a changelog.

I wanted to keep these tools around and make them easier to maintain. I chose **v1.0.0** as the first official release of BUPT Campus Running Simulator. From this version on, I track changes in Git and write release notes for each version.

Includes the Binhai Stadium track, a Windows Device Portal setup guide and an offline component for compatible Windows x64 systems.
