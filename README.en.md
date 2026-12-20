[简体中文](README.md) · **English**

# BUPT Campus Running Simulator

I built this tool around the track at Binhai Stadium after trying several route simulators with BUPT’s WeChat mini program, **BUPT智慧体育**.

**[Download v1.0.2 for Windows x64](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/download/v1.0.2/BUPT-Campus-Running-Simulator-v1.0.2-Setup-x64.exe)**

Choose **只看路线** to preview the track. To send simulated positions to Windows, choose **一键配置** (Quick setup). Setup leaves your location unchanged.

## First-time setup

**If Device Portal is already on**, you can usually finish in two steps.

1. Click **一键配置**. The app finds the local HTTPS address and verifies the certificate. When you see **证书已核对，请登录**, enter the username and password you set in Windows Device Portal.
2. Click **连接并保存** (Connect and save). When you see **配置完成**, you are ready. Select **在这台电脑上记住密码** to remember the password on this PC. By default it lasts only for this session.

**If Device Portal is off**, follow the prompts for any missing steps.

- **Missing component.** Review the changes and approve the Windows administrator prompt. Setup checks the bundled offline package against your system before installing it. The package is for compatible Windows x64 clients with component baseline 26100. If it does not match, setup stops and explains what to do next.
- **Restart required.** Save your work, choose **现在重启…** and confirm. Setup opens once at your next sign-in. You can also restart later and reopen **一键配置** yourself.
- **Windows settings required.** Click **打开 Windows 设置**. Turn on Developer Mode and Device Portal, keep authentication enabled, then create and save your portal credentials. Switch back to recheck automatically, or click **重新检测**.

Use the credentials you set in Device Portal. Keep your WeChat password and Windows sign-in PIN private. Device Portal supports network access, so use a dedicated password. If you choose to remember it, Windows protects the saved password under your current account. To remove it, choose **高级设置 → 忘记已存密码**.

## Using the simulator

1. Click **开始模拟** (Start simulation). Wait for **最近回读**, then open **BUPT智慧体育** in WeChat for Windows. Check that the map shows Binhai Stadium.
2. Click **开始乐跑** in the mini program. Wait for the timer to start and keep the running page visible.
3. In the simulator, click **点击「开始乐跑」后点这里** to start periodic refreshes. If a five-second countdown appears, hold the pointer over the home icon at the upper left of the mini program until binding succeeds.
4. Click **结束模拟并恢复定位** when finished. End the timer and activity separately in the mini program.

**只停止刷新（模拟继续）** pauses refreshes while location output continues. If you see **重试恢复**, click it and wait for confirmation. If needed, open **高级设置 → 打开门户首页** and check **Location → Override**. Turn it off manually only after confirming that no other session needs it.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| The certificate changed | Run **一键配置** again. Check the address before signing in. To replace an old certificate selection, choose **改用自动核对**. |
| Sign-in failed | Check the credentials and authentication setting in Windows Device Portal, then click **连接并保存**. |
| Windows is waiting for a position | Check the **最近回读** timestamp, then check Windows and desktop location permissions via **高级设置 → 位置权限**. |
| Refreshes increase but distance stands still | Check the mini program timer and restore its window. The simulator estimates distance. The mini program keeps its own record. |

For more help, open **使用说明** or the [Microsoft Device Portal guide](https://learn.microsoft.com/en-us/windows/advanced-settings/device-portal-desktop).

## Updates

Each time the main window opens, the app checks GitHub for a stable release in the background. Confirming a prompt opens the download link in your browser. Installation is manual. **使用说明 → 检查更新** opens the [releases page](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases).

Before upgrading, stop the simulation, confirm that normal location has returned and exit. If you previously used the installer, remove the old version in Windows Settings before running the new installer.
