[简体中文](README.md) · **English**

# BUPT Campus Running Simulator

I originally built this tool around the track at Binhai Stadium in Hainan. You can now choose from four courses, preview the route and optionally pause a simulation based on the distance displayed by BUPT’s WeChat mini program, **BUPT智慧体育**.

**[Download v1.0.7 for Windows x64](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/download/v1.0.7/BUPT-Campus-Running-Simulator-v1.0.7-Setup-x64.exe)**

The main window, setup dialog and help use a charcoal background, rounded panels and large white text for instructions. Primary actions such as **开始模拟** (Start simulation) appear as purple pill-shaped buttons with white text. Secondary buttons use dark text on light purple.

At higher Windows display scales, the main window sizes each row to fit the text. All six metrics keep their original font sizes and stay in two rows of three. If the window is too short, scroll down to see the rest.

Click **只看路线** to preview the track. Click the same button, now labeled **停止预览** (Stop preview), to finish. Preview leaves Windows location unchanged and does not refresh the mini program. When available, `127.0.0.1:29471` also provides simulated NMEA data to local GPS clients during preview.

To send simulated positions to Windows, choose **一键配置** (Quick setup) first. Setup leaves the simulation off.

## First-time setup

**Already using Windows Device Portal?** Click **一键配置** (Quick setup). The app checks the local certificate automatically. Sign in with your Device Portal credentials and click **连接并保存** (Connect and save). No certificate files are needed.

**If Device Portal is off**, follow the steps shown for your PC.

1. Approve the Windows administrator prompt if components are missing. The app checks and installs the bundled Developer Mode and WebDriver packages offline on compatible x64 Windows systems with the 26100 component baseline. If the packages do not match, setup stops.
2. Setup checks the result. **Continue without restarting unless Windows requires a restart.** If there are pending Windows updates, a regular restart may defer installation. Choose **Update and restart** when you are ready to apply those updates.
3. Click **打开 Windows 设置** (Open Windows Settings). Turn on Developer Mode and Device Portal. Keep authentication on and save a dedicated portal username and password. Switch back to the app to recheck, then click **连接并保存**.

Device Portal can allow network access, so keep authentication on. This app sends credentials only over local HTTPS. By default the password lasts for the current session. Choose **在这台电脑上记住密码** to protect it under your current Windows account. Use **忘记已存密码** to clear it.

## Which address should I use?

Settings may show an HTTP entry such as `http://localhost:50080` while the app signs in at `https://localhost:50443`. Port numbers can differ and vary by computer.

**一键配置** and **高级设置** (Advanced settings) open the same window. Automatic detection is usually enough. To specify a local address, open **高级设置**, check **手动填写本机地址**, enter a port or local URL and choose **重新检测** (Check again). Pasting the registered HTTP entry selects the corresponding HTTPS address. Check it before choosing **连接并保存**. Clear the checkbox to return to automatic detection.

## Choose a course

Click the course name at the top of the right-hand panel. Choose **海南滨海体育场** (Binhai Stadium in Hainan, the default), **沙河运动场** (Shahe), **西土城运动场** (Xitucheng) or **海南游泳馆旁田径场** (the track beside the swimming pool in Hainan). Switching courses resets the route and updates the diagram on the left. The three additional tracks are approximations based on public maps. Their positions and shapes have not been verified against official surveys.

All four courses use dark vector diagrams with the same track color, north at the top, south at the bottom and a **25 m** scale bar. As the legend shows, the **blue line** marks the route and the **pink dot** shows your current simulated position. Check the mini program for checkpoint locations and status.

Select the same course in the mini program yourself. The simulator only changes its own selection. A lock icon next to the course name indicates that you cannot switch courses while connecting, running, paused or waiting for location to return to normal. Click **停止预览** or **停止并恢复定位** and wait for it to finish before switching.

## Using the simulator

1. Click the main button **开始模拟** (Start simulation). The simulator waits for the mini program’s running page. Once you see **最近回读**, open **BUPT智慧体育** in WeChat for Windows and check that the map shows your selected course.
2. Click **开始乐跑** (Start run) yourself in the mini program. Keep only one **BUPT智慧体育** window open and **do not minimize it**. The simulator starts refreshing automatically when it detects **长按暂停** (Hold to pause) on the running page. Refreshes stop while the run is paused or the window is minimized and resume when the same page shows an active run again.
3. If the simulator cannot locate the home icon automatically, follow the prompt to hover over the icon at the upper left of the mini program for about five seconds. Move the pointer away once the simulator confirms the selection. No click is needed.
4. When finished, click the same main button, now labeled **停止并恢复定位** (Stop and restore location). The simulator stops refreshing, ends the simulation and restores normal Windows location. End the run and manage the record separately in the mini program.

If you see **重试恢复**, click it and wait for confirmation. If needed, open the local HTTPS address shown in the app in your browser and check **Location → Override**. Turn it off manually only after confirming that no other session needs it.

### Auto-pause using distance and checkpoints

After starting a simulation, click **自动暂停（关）** to turn on auto-pause. Click **自动暂停（开）** to turn it off. It is off by default and unavailable in route preview. Keep just one **BUPT智慧体育** window open on the running page and **do not minimize it**. It can stay in the background or on another monitor as long as WeChat provides the page’s accessible text and pause button location and responds to the hold action.

At the start of each session, the simulator picks and displays a random starting distance between **5.01 and 5.89 km**. Toggling auto-pause keeps the same value. This threshold applies only to auto-pause. Periodic refreshes can start earlier. With auto-pause on, the simulator starts checking distance and checkpoints in the running page’s accessible text once its estimate reaches this threshold. It reads locally without capturing or uploading screenshots. If the displayed distance is unavailable, it never substitutes its estimate.

**To trigger a pause**, two consecutive readings from the same window must each show **more than 5.00 km and less than 6.00 km** and confirm all checkpoints. Exactly 5.00 or 6.00 km does not qualify.

- **Missing checkpoints.** A pink message shows which checkpoints are missing and how far away they are. In the mini program, hold **长按暂停**, click **继续跑步** (Resume) and check the status yourself. The simulator keeps monitoring. It never checks in for you or resumes a run in WeChat.
- **Unreadable distance or uncertain checkpoint status.** Check that WeChat is still on the running page while the simulator retries. It must be able to verify at least two checkpoints and their individual statuses. Distance alone cannot trigger a pause. Refreshing cannot guarantee that missing checkpoints will register. Check the final distance and score in the mini program.
- **Conditions met.** The simulator pauses its clock, movement and automatic refreshes. It rechecks the same running page, tries once to hold **长按暂停** and looks for both **继续跑步** and **结束跑步** (End run). If it cannot confirm the result, check WeChat and pause manually if necessary.

After an automatic pause, the auto-pause toggle changes to **继续模拟** (Resume simulation). Click it to resume only the simulator. Auto-pause will not trigger again in this session. To keep running, click **继续跑步** yourself in the mini program. The simulator never resumes, ends or submits a run in WeChat.

The simulated position remains active while paused. You can click the main **停止并恢复定位** button to end the session without resuming first.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| The certificate changed | Check the local address and system clock, choose **重新检测**, then sign in again. |
| The manual address fails | Confirm the port or clear **手动填写本机地址** and click **重新检测**. |
| Sign-in failed | Check the credentials and authentication setting in Windows Device Portal, then click **连接并保存**. |
| Windows is waiting for a position | Check the **最近回读** timestamp, then check Windows and desktop location permissions under **Windows Settings → Privacy & security → Location**. |
| The simulator is still waiting for the running page | Check that you clicked **开始乐跑** in WeChat. Keep only one **BUPT智慧体育** window open on the running page and leave it unminimized. If prompted, hover over the home icon at the upper left. |
| Refreshes increase but distance stands still | Check the mini program timer and restore its window. The simulator estimates distance. The mini program keeps its own record. |
| Auto-pause did not trigger | Check the session’s starting distance, the distance shown in WeChat and the checkpoint status. A change of window, an unexpected jump or a reading of 6.00 km or more turns auto-pause off. Check WeChat and pause manually if necessary. |

For more help, open **使用说明** or the [Microsoft Device Portal guide](https://learn.microsoft.com/en-us/windows/advanced-settings/device-portal-desktop).

## Updates

Each time the main window opens, the app checks GitHub for a stable release in the background. Confirming a prompt opens the download link in your browser. Installation is manual. **使用说明 → 检查更新** opens the [releases page](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases).

**If you installed v1.0.0 through v1.0.6 with the Windows setup wizard, you can upgrade directly to v1.0.7.** You can skip intermediate releases and keep your current installation.

End the simulation, confirm that normal location has returned and quit the app. Open the v1.0.7 installer, check the installed version, folder and installation scope, then click **确认升级** (Confirm upgrade). Setup keeps your files, shortcuts and preferences. Cancel to keep the current version. To choose a different folder, uninstall the app in Windows Settings first.

Uninstalling keeps preferences and leaves Device Portal in place. To remove a saved password, click **忘记已存密码** before uninstalling.

At first launch, the app checks only its former certificate folder. It removes exact copies of the local Device Portal public certificates held by Windows and leaves the Windows certificate store and other folders untouched.
