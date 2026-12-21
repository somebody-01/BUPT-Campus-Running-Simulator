[简体中文](README.md) · **English**

# BUPT Campus Running Simulator

I built this tool around the track at Binhai Stadium after trying several route simulators with BUPT’s WeChat mini program, **BUPT智慧体育**.

**[Download v1.0.3 for Windows x64](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/download/v1.0.3/BUPT-Campus-Running-Simulator-v1.0.3-Setup-x64.exe)**

Choose **只看路线** to preview the track. To send simulated positions to Windows, choose **一键配置** (Quick setup). Setup and route preview leave Windows location unchanged. When available, `127.0.0.1:29471` also provides simulated NMEA data to local GPS clients during preview.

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

## Using the simulator

1. Click **开始模拟** (Start simulation). Wait for **最近回读**, then open **BUPT智慧体育** in WeChat for Windows. Check that the map shows Binhai Stadium.
2. Click **开始乐跑** in the mini program. Wait for the timer to start and keep the running page visible.
3. In the simulator, click **点击「开始乐跑」后点这里** to start periodic refreshes. If a five-second countdown appears, hold the pointer over the home icon at the upper left of the mini program until binding succeeds.
4. Click **结束模拟并恢复定位** when finished. End the timer and activity separately in the mini program.

**只停止刷新（模拟继续）** pauses refreshes while location output continues. If you see **重试恢复**, click it and wait for confirmation. If needed, open the local HTTPS address shown in the app in your browser and check **Location → Override**. Turn it off manually only after confirming that no other session needs it.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| The certificate changed | Check the local address and system clock, choose **重新检测**, then sign in again. |
| The manual address fails | Confirm the port or clear **手动填写本机地址** and click **重新检测**. |
| Sign-in failed | Check the credentials and authentication setting in Windows Device Portal, then click **连接并保存**. |
| Windows is waiting for a position | Check the **最近回读** timestamp, then check Windows and desktop location permissions under **Windows Settings → Privacy & security → Location**. |
| Refreshes increase but distance stands still | Check the mini program timer and restore its window. The simulator estimates distance. The mini program keeps its own record. |

For more help, open **使用说明** or the [Microsoft Device Portal guide](https://learn.microsoft.com/en-us/windows/advanced-settings/device-portal-desktop).

## Updates

Each time the main window opens, the app checks GitHub for a stable release in the background. Confirming a prompt opens the download link in your browser. Installation is manual. **使用说明 → 检查更新** opens the [releases page](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases).

**Upgrading from v1.0.2?** Stop the simulation, confirm that normal location has returned and quit the app. Open the new installer, review the version and path, then click **确认升级** (Confirm upgrade). The installer keeps your folder, installation scope, shortcuts and preferences. Cancel to keep your current version. To change the location or upgrade from an earlier version, remove the old app in Windows Settings first.

Uninstalling keeps preferences and leaves Device Portal in place. To remove a saved password, click **忘记已存密码** before uninstalling.

At first launch, the app checks only its former certificate folder. It removes exact copies of the local Device Portal public certificates held by Windows and leaves the Windows certificate store and other folders untouched.
