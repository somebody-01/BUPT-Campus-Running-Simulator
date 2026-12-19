[简体中文](README.md) · **English**

# BUPT Campus Running Simulator

BUPT uses a WeChat mini program called **BUPT智慧体育** for campus runs. I tried several route simulators on Windows and found them awkward to use with the mini program, so I built my own for the track at Binhai Stadium.

[Download v1.0.1 for Windows x64](https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases/download/v1.0.1/BUPT-Campus-Running-Simulator-v1.0.1-Setup-x64.exe)

## First run

Open **使用说明 → 初次配置教程** for the setup guide. You can preview the route in the main window without Windows Device Portal. To send the simulated position to apps that use Windows location services, follow these steps.

1. Search for Developer Mode in Windows Settings and enable it with administrator privileges. Turn on Device Portal, enable authentication and set a portal username and password. If the switch won’t turn on, see the next section.
2. In the simulator, open **设备门户设置** and click **检测本机地址** to find the local address. Check the HTTPS port and enter your portal credentials. Click **使用自动核对** to review the certificate, then **测试连接** to test the connection.
3. Once you see **连接成功**, tick **开始模拟时，将位置发送到 Windows 设备门户** and click **应用设置**. The app keeps the password only for this session. Enter it again next time.

## Trouble downloading the Device Portal component?

This can be the trickiest part of setup. If Windows reports a missing Developer Mode package, open **设备门户设置 → 从镜像拉取并配置…**.

- **If you see 内置离线组件**, try that first. The app includes an offline Developer Mode package and shows this option only on compatible systems.
- **If the option is missing**, use Windows Update or select a Windows Languages and Optional Features image that matches your system.

**仅获取组件** only prepares the files. To install them, click **获取并自动配置** and follow the Windows prompts. After installing a new component, save your work and restart your PC. Turn Device Portal back on, set up authentication, then click **重新检测** in the simulator.

If you’re stuck, a trusted AI assistant that processes files locally can inspect the main executable, `北邮校园跑模拟器.exe`, alongside a redacted error message to help identify missing components or settings. **Keep usernames, passwords, tokens and private keys out of the conversation.**

## Starting and stopping

Click **开始模拟** to watch the route in the main window. If Device Portal is enabled, wait for **最近回读** before checking the map. The in-app guide under **使用说明** covers sampling.

**Click 停止模拟 when you’re done.** The **停止采样** button stops sampling only. Location output continues. Confirm that Windows has returned to its normal location before exiting. If the app can’t confirm this, click **重试恢复** or turn off **Override** on the **Location** page in Device Portal.

## Updates

You can check for updates under **使用说明 → 检查更新**.

Starting with v1.0.1, the app checks GitHub for stable releases in the background at startup, at most once per user per day. A prompt appears only for a newer version with a matching download. Confirming opens the download in your browser. Nothing is installed automatically. You can dismiss the prompt or work offline.

Upgrade from v1.0.0 manually. On Windows, download the new installer, close the app and uninstall the previous NSIS version before running the new installer.
