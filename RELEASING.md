# 北邮校园跑模拟器 · 版本发布流程

[English](#english) · [更新日志](CHANGELOG.md) · [版本标签](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/tags) · [发布记录](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases)

### 保留跨版本升级路径

更新本版日志和版本号后，在隔离的 Windows 环境中准备升级清单。使用 Python 3.11 或更高版本和 7-Zip。若 7-Zip 安装在其他位置，请给登记命令加上 `--seven` 并指定 `7z.exe` 的完整路径。

下载上一正式版的 Windows x64 安装程序和 `SHA256SUMS.txt`，放在仓库旁以版本号命名的文件夹中。从仓库根目录运行以下命令。示例为 v1.0.4 登记 v1.0.3，以后请将 `$version` 改为当时的上一正式版。

```powershell
$version = 'v1.0.3'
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

### 核对跑区和自动暂停

逐一预览四个跑区，核对名称、地图和轨迹是否对应。确认连接、运行、暂停或等待定位恢复时无法切换跑区，结束后才可切换。

在隔离环境里用模拟跑步页核对以下行为。说明验证结果时，区分模拟页面和真实微信环境。

- 核对按钮默认关闭、可手动取消。每轮在估算里程 5.01 至 5.89 公里之间随机选定识别起点，反复开关保持不变。达到起点后才读取微信窗口中 `Page-Frame` 的无障碍文字。
- 检查后台窗口、副屏和不同缩放比例，确认输入只发给目标跑步页。最小化、出现多个同名窗口或微信未提供可靠信息时不执行长按。
- 测试小程序读数 5.00、5.01、5.99 和 6.00 公里。只有同一窗口连续两次可信读数均大于 5.00 公里且小于 6.00 公里，且两次均确认全部点位已打卡，才允许触发。检查读数缺失、跳变、窗口改变和打卡状态不明时的提示。
- 以未打卡点位验证红字提示和手动暂停再继续的说明。确认程序不会自动补卡。满足暂停条件后只尝试长按一次，未确认 **继续跑步** 和 **结束跑步** 时提示手动核对。继续模拟后本轮不再触发，也不会在小程序中继续、结束或提交。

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

Download the previous stable Windows x64 installer and its `SHA256SUMS.txt` to a folder named after that version alongside the repository. Run the [PowerShell example above](#保留跨版本升级路径) from the repository root. It registers v1.0.3 for the v1.0.4 release. For future builds, set `$version` to the previous stable release.

Keep `installer/previous.json` as the fixed v1.0.2 baseline and retain all existing entries in `installer/upgrade-history.json`. Commit the new inventory with the code. Test direct upgrades from the previous release and at least one older release. Check the original version, folder and scope in the wizard and verify that user files, preferences and shortcuts survive. Cancel once and check the original installation. Simulate a failure midway through an upgrade and verify that rollback restores the old files and registration.

### Check courses and auto-pause

Preview each of the four courses. Match the course name, map and route. Check that switching is disabled while connecting, running, paused or waiting for normal location to return, and becomes available again after the session ends.

Use a simulated running page in an isolated environment for the checks below. Distinguish these checks from live WeChat verification when reporting results.

- Check that auto-pause starts off and can be cancelled. Each session picks a random starting distance between 5.01 and 5.89 km. Toggling the option must retain that value. Reading accessible text from the WeChat window’s `Page-Frame` starts only when the simulator’s estimate reaches that distance.
- Check a background window, a second monitor and different display scales. Verify that input targets only the running page. A minimized window, multiple matching windows or unreliable page information must prevent the hold attempt.
- Test displayed distances of 5.00, 5.01, 5.99 and 6.00 km. Require two consecutive reliable readings from the same window, each above 5.00 km and below 6.00 km with all checkpoints confirmed. Check messages for missing or inconsistent readings, a change of window and uncertain checkpoint status.
- Verify the red warning and instructions to pause and resume manually for missing checkpoints. Confirm there is no automatic check-in. When all conditions are met, check for a single hold attempt and a prompt to check WeChat manually if **继续跑步** and **结束跑步** cannot both be confirmed. Resuming the simulation must not trigger a second pause. The simulator must never resume, end or submit a run in the mini program.

### Release steps

1. **Update the bilingual changelog.** Add Chinese and English entries to the root [CHANGELOG.md](CHANGELOG.md#english). Use the same `vMAJOR.MINOR.PATCH` version, release date and release link in both sections.
2. **Commit the release.** Check the application and installer versions and the download links in both READMEs. Test a fresh installation and the upgrade paths above. End the simulation and verify that normal location has returned before upgrading. Check the saved preferences afterward. Commit the code and changelog together on `main` and record the full release commit ID.
3. **Create an annotated tag using the commit date.** Point the tag directly at that release commit. Use its committer timestamp as the tagger timestamp, preserving the original time zone and seconds.
4. **Extract the bilingual release notes automatically.** When creating the tag, use the local release tool to extract the matching Chinese and English entries from `CHANGELOG.md` at the release commit. Check the preview for missing translations or text from other versions. Use the verified text for the tag annotation and as the basis for the GitHub release notes.
5. **Push to GitHub and verify the release.** Push `main` and the new tag, then publish the version on [GitHub Releases](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases). Confirm the tag object has type `tag` and points to the commit from step 2. Check its timestamp and both languages. Verify the links for the Windows x64 installer, full package and SHA-256 checksums, then compare the downloaded files with the published checksums.
