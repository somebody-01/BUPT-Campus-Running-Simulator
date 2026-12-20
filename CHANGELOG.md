# 北邮校园跑模拟器 · 更新日志

[English](#english) · [发布流程](RELEASING.md) · [Release process](RELEASING.md#english)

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
