# 北邮校园跑模拟器 · 版本发布流程

[English](#english) · [更新日志](CHANGELOG.md) · [版本标签](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/tags) · [发布记录](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases)

### 保留跨版本升级路径

更新本版日志和版本号后，在隔离的 Windows 环境中准备升级清单。使用 Python 3.11 或更高版本和 7-Zip。若 7-Zip 安装在其他位置，请给登记命令加上 `--seven` 并指定 `7z.exe` 的完整路径。

下载上一正式版的 Windows x64 安装程序和 `SHA256SUMS.txt`，放在仓库旁以版本号命名的文件夹中。从仓库根目录运行以下命令。示例为 v1.0.7 登记 v1.0.6，以后请将 `$version` 改为当时的上一正式版。

```powershell
$version = 'v1.0.6'
$folder = Join-Path '..' $version
$name = "BUPT-Campus-Running-Simulator-$version-Setup-x64.exe"
$setup = Join-Path $folder $name
$lines = @(Get-Content -LiteralPath (Join-Path $folder 'SHA256SUMS.txt') | Where-Object { $_.EndsWith("  $name") })
if ($lines.Count -ne 1) { throw "Expected one checksum for $name" }
$hash = ($lines[0] -split '  ')[0]
python -I -B installer/register_upgrade.py --version $version --setup $setup --sha256 $hash
if ($LASTEXITCODE) { throw 'Registration failed' }
python -I -B installer/test_upgrade.py -v
if ($LASTEXITCODE) { throw 'Inventory tests failed' }
```

`installer/previous.json` 是固定的 v1.0.2 基线。保留它和 `installer/upgrade-history.json` 中所有旧条目，将新增清单随代码一起提交。打包后，分别用上一版和至少一个更早的版本直接升级，核对向导显示的实际旧版本、原目录和安装范围。检查用户文件、设置和快捷方式是否保留。取消升级后核对原安装，模拟升级中途失败后检查旧版文件和注册信息是否恢复。

### 核对跑区、主按钮和自动暂停

检查主窗口、程序内的配置窗口和使用说明是否统一采用炭灰色背景（`#1E1E1E`）、圆角面板和大号白色说明文字。确认胶囊形主按钮在常态下为紫底（`#4E3282`）白字，次要按钮为浅紫底深色字。分别检查鼠标悬停、按下、键盘聚焦和禁用状态。切换显示缩放比例，核对文字、图例、按钮边缘和面板圆角是否完整。

分别将 Windows 显示缩放设为 100%、125%、150% 和 200%，每次重新启动程序，检查整个主窗口。单独查看指标控件无法确认外层面板是否遮挡内容。分别在初始状态和路线预览中，核对六项指标仍为两排三列，字号保持不变，标签和数值上下边缘均完整。缩小窗口高度，滚动到底部，确认能看全第二排和下方内容，再放大窗口检查布局是否恢复。

逐一预览四个跑区，对照上一版核对跑区名称、路线和跑动方向。检查左侧矢量示意图均为上北下南，跑道颜色一致，25 米比例尺与图中距离相符，图例中的蓝线和粉色圆点分别对应路线和当前模拟位置。确认海南滨海体育场不再显示旧截图和黑色检测点标记。连接、运行、暂停或等待定位恢复时，确认跑区名称旁显示锁图标且无法切换跑区，结束后才可切换。

点 **只看路线** 后，确认同一按钮变为 **停止预览**。预览时不更改 Windows 定位，也不等待或刷新微信跑步页。

在隔离环境里用模拟跑步页核对以下行为。说明验证结果时，区分模拟页面和真实微信环境。

- 点 **开始模拟** 后先等待，确认不会替用户点 **开始乐跑**。只有唯一、未最小化的「BUPT智慧体育」窗口明确显示 **长按暂停** 时才自动刷新。测试未开跑、暂停、最小化和多个同名窗口时不刷新，回到同一跑步页继续跑步后自动恢复刷新。
- 分别验证自动绑定和备用操作。自动绑定失败时，按提示将鼠标停在小程序左上角的小房子图标上约 5 秒，确认无需点击即可绑定。
- 在等待跑步页、刷新中和自动暂停后三种状态下，分别点同一主按钮 **停止并恢复定位**，核对刷新和模拟一起停止，Windows 定位恢复。确认没有单独控制刷新的按钮。
- 核对自动暂停默认关闭、可手动取消。每轮在估算里程 5.01 至 5.89 公里之间随机选定识别起点，反复开关保持不变。达到起点后才用微信窗口中 `Page-Frame` 的无障碍文字核对自动暂停所需的里程和打卡状态。定时刷新不受该起点限制。
- 检查后台窗口、副屏和不同缩放比例，确认输入只发给目标跑步页。最小化、出现多个同名窗口或微信未提供可靠信息时不执行长按。
- 测试小程序读数 5.00、5.01、5.99 和 6.00 公里。只有同一窗口连续两次可信读数均大于 5.00 公里且小于 6.00 公里，且两次均确认全部点位已打卡，才允许触发。检查读数缺失、跳变、窗口改变和打卡状态不明时的提示。
- 以未打卡点位验证粉红色文字提示和手动暂停再继续的说明。确认程序不会自动补卡。满足暂停条件后只尝试长按一次，未确认 **继续跑步** 和 **结束跑步** 时提示手动核对。检查自动暂停开关变为 **继续模拟**。点它只恢复模拟器，本轮不再触发自动暂停，也不会在小程序中继续、结束或提交。

### 发布步骤

1. **更新中英文日志。** 在仓库根目录的 [CHANGELOG.md](CHANGELOG.md) 中分别写好中文和英文条目。两处使用相同的版本号、发布日期和发布页链接，版本号沿用 `v主版本.次版本.修订号` 格式。
2. **提交对应版本的代码。** 核对程序、安装包的版本号和中英文 README 的下载链接。验证全新安装及上述升级流程。升级前先结束模拟并确认定位已恢复，升级后检查个人设置。把本次代码改动与更新日志一起提交到 `main`，记下发布提交的完整编号。
3. **按提交日期创建附注标签。** 让新标签直接指向这次发布提交。标签时间取该提交的提交者时间，精确到秒并保留原始时区。
4. **自动提取中英文更新说明。** 创建标签时，用本地发布工具从发布提交的 `CHANGELOG.md` 中按版本号自动提取两种语言的正文。预览并确认内容齐全、只包含本版改动后，将其写入标签附注，并据此编写 GitHub 发布说明。
5. **同步到 GitHub 并核对发布内容。** 推送 `main` 和本次标签，在 [GitHub Releases](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases) 发布对应版本。确认标签对象类型为 `tag`，指向第 2 步的提交，核对时间和中英文说明。逐项检查 Windows x64 安装程序、完整离线包和 SHA-256 校验文件，确认下载链接有效、文件校验值一致。

## English

**BUPT Campus Running Simulator · Release process**

[中文](RELEASING.md) · [Changelog](CHANGELOG.md#english) · [Tags](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/tags) · [Releases](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases)

### Preserve upgrades from earlier releases

After updating the changelog and version, use an isolated Windows environment with Python 3.11 or later and 7-Zip. If 7-Zip is outside its default folder, pass `--seven` with the full path to `7z.exe` when registering the installer.

Download the previous stable Windows x64 installer and its `SHA256SUMS.txt` to a folder named after that version alongside the repository. Run the [PowerShell example above](#保留跨版本升级路径) from the repository root. It registers v1.0.6 for the v1.0.7 release. For future builds, set `$version` to the previous stable release.

Keep `installer/previous.json` as the fixed v1.0.2 baseline and retain all existing entries in `installer/upgrade-history.json`. Commit the new inventory with the code. Test direct upgrades from the previous release and at least one older release. Check the original version, folder and scope in the wizard and verify that user files, preferences and shortcuts survive. Cancel once and check the original installation. Simulate a failure midway through an upgrade and verify that rollback restores the old files and registration.

### Check courses, the main button and auto-pause

Check that the main window, in-app configuration and help use a charcoal background (`#1E1E1E`), rounded panels and large white text for instructions. Check the pill-shaped buttons in their default state. Primary buttons should have white text on purple (`#4E3282`), and secondary buttons should have dark text on light purple. Test hover, pressed, keyboard focus and disabled states. Check for clipped text, legends, button edges and panel corners at different display scales.

Set Windows display scaling to 100%, 125%, 150% and 200% in turn. Relaunch the app at each scale and inspect the entire main window. Checking individual controls alone can miss clipping by a parent panel. Both at startup and during route preview, check that the six metrics retain their font sizes and appear in two rows of three. Inspect the top and bottom edges of every label and value. Shorten the window, scroll to the bottom and verify that the entire second row and the content below it are accessible. Enlarge the window again and check that the layout recovers.

Preview all four courses and compare their names, routes and running directions with the previous release. Check that each vector diagram on the left has north at the top, south at the bottom, the same track color and an accurate 25 m scale bar. Match the blue line and pink dot in the legend to the route and current simulated position. Verify that the Binhai Stadium view no longer shows the old screenshot or black checkpoint markers. Check that a lock icon appears next to the course name and switching is disabled while connecting, running, paused or waiting for normal location to return. Verify that you can switch courses again after the session ends.

Click **只看路线** and verify that the same button changes to **停止预览**. Preview must leave Windows location unchanged and never wait for or refresh the WeChat running page.

Use a simulated running page in an isolated environment for the checks below. Distinguish these checks from live WeChat verification when reporting results.

- Click **开始模拟** and verify that the simulator waits for the user to click **开始乐跑**. Check that refreshes start automatically only when a single **BUPT智慧体育** window is open, unminimized and clearly shows **长按暂停**. Verify that there are no refreshes before the run, while paused or minimized, or with multiple matching windows. Refreshes should resume automatically when the same page shows an active run again.
- Test both automatic and manual identification of the home icon. When automatic identification fails, follow the prompt to hover over the icon at the upper left of the mini program for about five seconds. Verify that no click is required.
- Test the same main button, **停止并恢复定位**, while waiting for the running page, during refreshes and after an automatic pause. Each time, verify that both refreshes and simulation stop and that normal Windows location returns. Check that there is no separate refresh button.
- Check that auto-pause starts off and can be cancelled. Each session picks a random starting distance between 5.01 and 5.89 km. Toggling the option must retain that value. The simulator should use accessible text from WeChat’s `Page-Frame` to check distance and checkpoints for auto-pause only after reaching that estimate. Periodic refreshes can start earlier.
- Check a background window, a second monitor and different display scales. Verify that input targets only the running page. A minimized window, multiple matching windows or unreliable page information must prevent the hold attempt.
- Test displayed distances of 5.00, 5.01, 5.99 and 6.00 km. Require two consecutive reliable readings from the same window, each above 5.00 km and below 6.00 km with all checkpoints confirmed. Check messages for missing or inconsistent readings, a change of window and uncertain checkpoint status.
- Verify the pink warning and instructions to pause and resume manually for missing checkpoints. Confirm there is no automatic check-in. When all conditions are met, check for a single hold attempt and a prompt to check WeChat manually if **继续跑步** and **结束跑步** cannot both be confirmed. Verify that the auto-pause toggle becomes **继续模拟**. Clicking it should resume only the simulation without triggering another automatic pause. The simulator must never resume, end or submit a run in the mini program.

### Release steps

1. **Update the bilingual changelog.** Add Chinese and English entries to the root [CHANGELOG.md](CHANGELOG.md#english). Use the same `vMAJOR.MINOR.PATCH` version, release date and release link in both sections.
2. **Commit the release.** Check the application and installer versions and the download links in both READMEs. Test a fresh installation and the upgrade paths above. End the simulation and verify that normal location has returned before upgrading. Check the saved preferences afterward. Commit the code and changelog together on `main` and record the full release commit ID.
3. **Create an annotated tag using the commit date.** Point the tag directly at that release commit. Use its committer timestamp as the tagger timestamp, preserving the original time zone and seconds.
4. **Extract the bilingual release notes automatically.** When creating the tag, use the local release tool to extract the matching Chinese and English entries from `CHANGELOG.md` at the release commit. Check the preview for missing translations or text from other versions. Use the verified text for the tag annotation and as the basis for the GitHub release notes.
5. **Push to GitHub and verify the release.** Push `main` and the new tag, then publish the version on [GitHub Releases](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases). Confirm the tag object has type `tag` and points to the commit from step 2. Check its timestamp and both languages. Verify the links for the Windows x64 installer, full package and SHA-256 checksums, then compare the downloaded files with the published checksums.
