[简体中文](README.md) · **English**

# BUPT Campus Running Simulator

Preview four running routes on Windows or simulate location through Windows Device Portal for use with **BUPT智慧体育** in WeChat for Windows.

**[Download v1.0.8 for Windows x64](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/download/v1.0.8/BUPT-Campus-Running-Simulator-v1.0.8-Setup-x64.exe)**

## Anti-cheating rules and compatibility

Before each refresh, the simulator waits for Device Portal to confirm a new position. It then checks that only one **BUPT智慧体育** window is open, that it is not minimized and that it shows an active run. If any check fails, the simulator skips that refresh. These checks help prevent unintended clicks. Follow your university’s running and anti-cheating rules. **The simulator cannot guarantee that a run will count. The university makes that decision.**

If a WeChat or mini program update prevents the simulator from detecting the running page or refreshing it, I will investigate and release a compatibility update as soon as possible. Check **使用说明 → 检查更新** (Help → Check for updates) for new releases.

## Quick start

For a new installation, choose the installation scope, shortcuts and a dedicated empty folder in the wizard. Open the simulator after installation. Setup leaves Device Portal and Windows location unchanged. If you already have an older version, see [Updates and upgrades](#updates-and-upgrades).

**To preview a route**, select a course in the main window, click **只看路线** (Preview route), then click **停止预览** (Stop preview) when done. If the main button says **开始模拟** or **先登录门户**, switch modes under **高级设置 → 只看路线** first, then click **只看路线** in the main window. Preview keeps saved account settings, leaves Windows location unchanged and does not refresh WeChat. When available, `127.0.0.1:29471` also provides simulated NMEA data to local GPS clients during preview.

### Using the simulator with WeChat

**Refreshes can interrupt typing, text composition or dragging.** This can happen every 3–5 seconds even when the mini program is in the background or on a second monitor. To avoid interruptions, pause the run manually in WeChat and check that refreshes have stopped.

1. To connect to Device Portal for the first time, click **一键配置** (Quick setup) in the main window and follow [First-time setup](#first-time-setup). If the main button says **先登录门户** (Sign in to Device Portal), click it to sign in again.
2. Select a course from the drop-down list at the top right of the main window. Click **开始模拟** (Start simulation) and wait for **最近回读** (Latest readback) under **定位状态** (Location status).
3. Open **BUPT智慧体育** in WeChat for Windows. Select the same course, check the map position and click **开始乐跑** (Start run). Keep only one **BUPT智慧体育** window open. It can stay in the background or on another monitor. **Do not minimize it.**
4. The simulator starts refreshing when it detects **长按暂停** (Hold to pause) on the running page. If prompted, bring the mini program to the foreground and hover over the center of the home icon at the top left for about five seconds. Move the pointer away when **小房子已绑定** appears. No click is needed.
5. To pause the run, hold **长按暂停** on the running page in WeChat. Only refreshes stop. **The simulator keeps timing and sending positions.** To continue, click **继续跑步** (Resume run) on the same page. Refreshes resume automatically.
6. To finish, pause the run manually in WeChat, click **结束跑步** (End run), then check and submit the record. Click **停止并恢复定位** (Stop and restore location) in the simulator and wait for confirmation that the location override has ended before you exit.

## Reading the main window

For example, **估算里程 0.43 公里** is a 0.43 km estimate based on the simulated route. **已刷新 22 次** means the simulator has sent 22 refresh actions to the mini program. For the recorded distance, check **公里数** on the running page in WeChat.

| Display | What it tells you |
| --- | --- |
| **估算里程**, **模拟用时** and pace | The simulator starts its clock at **开始模拟** and estimates distance and pace from the route. WeChat starts timing at **开始乐跑**, so the values can differ. |
| **已刷新** and **坐标时刻** | The count tracks refresh actions sent to the mini program, typically every 3–5 seconds. The timestamp shows the simulation time associated with the last position used for a refresh. A refresh does not confirm that WeChat recorded more distance. |
| **最近回读** next to **设备门户** | The last time the local Device Portal confirmed the simulated coordinates. |
| **Windows 已读到模拟位置** | Windows location services reported positions that match the simulated route. Check the map in WeChat as well. |
| **公里数** on the WeChat running page | Check the mini program for the actual distance and run record. |

If the window is short, scroll down in the right panel to see **定位状态**.

## Choose a course

Choose **海南滨海体育场** (Binhai Stadium in Hainan, the default), **沙河运动场** (Shahe), **西土城运动场** (Xitucheng) or **海南游泳馆旁田径场** (the track beside the swimming pool in Hainan). Switching courses resets the route and updates the diagram on the left. The three additional tracks are approximations based on public maps. Their positions and shapes have not been verified against official surveys.

Each course includes offline outlines of nearby buildings, roads and sports facilities. Use them for orientation only. The diagrams reference [© OpenStreetMap contributors (ODbL)](https://www.openstreetmap.org/copyright) and [publicly viewable imagery](https://www.arcgis.com/home/item.html?id=10df2279f9684e4a9f6a7f08febac2a9).

North is at the top of the map, with a **25 m** scale bar. The **blue line** marks the route and the **pink dot** shows your current simulated position.

A lock icon appears beside the course name while connecting, previewing, running or restoring location. Wider windows also display **已锁定** (Locked). Pausing in WeChat leaves the course locked. Click **停止预览** or **停止并恢复定位** and wait for the lock to disappear before switching courses. The simulator does not change your selection in WeChat.

## First-time setup

In the main window, click **一键配置** (Quick setup). If Windows Device Portal is already on, wait for the simulator to verify the local address and certificate. Enter the portal username and password, then click **连接并保存** (Connect and save). You do not need to import or export any certificates. Your Windows sign-in PIN cannot be used here.

If Device Portal is off, follow the steps shown for your PC.

1. If components are missing, follow the setup prompt. If you see **继续配置** (Continue setup), click it, then approve the Windows administrator prompt. The app installs the bundled Developer Mode and WebDriver packages offline on compatible x64 Windows systems with the 26100 component baseline. It skips incompatible packages and does not download replacements.
2. Setup checks the result. **Continue without restarting unless Windows requires a restart.** If there are pending Windows updates, a regular restart may defer installation. Choose **Update and restart** when you are ready to apply those updates.
3. Click **打开 Windows 设置** (Open Windows Settings). Turn on Developer Mode and Device Portal. Keep authentication on and save a dedicated portal username and password. Switch back to the app to recheck. Once it verifies the certificate, enter those credentials and click **连接并保存**.

Device Portal can allow network access, so keep authentication on. The simulator sends credentials only over a verified local HTTPS connection. By default the password lasts for the current session. Choose **在这台电脑上记住密码** to protect it under your current Windows account. Use **忘记已存密码** to clear it.

### Which address should I use?

Settings may show an HTTP entry such as `http://localhost:50080` while the app signs in at `https://localhost:50443`. Port numbers can differ and vary by computer.

**一键配置** and **高级设置** (Advanced settings) open the same window. Automatic detection is usually enough. To specify a local address, open **高级设置**, check **手动填写本机地址**, enter a port or local URL and choose **重新检测** (Check again). Pasting the registered HTTP entry selects the corresponding HTTPS address. Check it before choosing **连接并保存**. Clear the checkbox to return to automatic detection.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| The certificate changed | Check the local address and system clock, choose **重新检测**, then sign in again. |
| The manual address fails | Confirm the port or clear **手动填写本机地址** and click **重新检测**. |
| Sign-in failed | Check the credentials and authentication setting in Windows Device Portal, then click **连接并保存**. |
| The simulator is waiting for a Windows position | Check that the **最近回读** timestamp changes, then check Windows and desktop location permissions under **Windows Settings → Privacy & security → Location**. |
| Waiting for the running page or refreshes stopped | Check that you clicked **开始乐跑** in WeChat. Pausing the run or minimizing the window suspends refreshes. Restore the original window and resume on the same running page to restart refreshes. |
| Refreshes increase but distance stands still | Check that the WeChat timer and **最近回读** are advancing. Check **公里数** in WeChat. |
| **重试恢复** appears or a different location session is active | Stop any other session in its original app. If **重试恢复** (Retry restore) appears, click it and wait for confirmation. If needed, open the local HTTPS address shown in the app and check **Location → Override**. Turn it off manually only after confirming that no other session needs it. |

Open **使用说明** (Help) and choose **怎么用** (How to use) for the running controls or **首次配置** (First-time setup) for Device Portal. You can also consult the [Microsoft Device Portal guide](https://learn.microsoft.com/en-us/windows/advanced-settings/device-portal-desktop).

## Updates and upgrades

Each time the main window opens, the app checks GitHub for a stable release in the background. Confirming a prompt opens the download link in your browser. Installation is manual. **使用说明 → 检查更新** opens the [releases page](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases).

**If you installed v1.0.0 through v1.0.7 with the Windows setup wizard, you can upgrade directly to v1.0.8.** You can skip intermediate releases and keep your current installation.

End the simulation, confirm that normal location has returned and quit the app. Open the v1.0.8 installer, check the installed version, folder and installation scope, then click **确认升级** (Confirm upgrade). Setup keeps your files, shortcuts and preferences. Cancel to keep the current version. To choose a different folder, uninstall the app in Windows Settings first.

Uninstalling keeps preferences and leaves Device Portal in place. To remove a saved password, click **忘记已存密码** before uninstalling.

At first launch, the app checks only its former certificate folder. It removes exact copies of the local Device Portal public certificates held by Windows and leaves the Windows certificate store and other folders untouched.
