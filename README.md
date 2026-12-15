# C 盘清理专家 · CDisk Cleaner

一个 **绿色免安装、单文件** 的 Windows C 盘清理小工具。只清可再生的缓存，绝不误删文档 / 程序 / 系统文件。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0f6cbd)
![license](https://img.shields.io/badge/license-MIT-green)
![release](https://img.shields.io/github/v/release/Gracetechvip/cdrive-cleaner?include_prereleases&label=release)

> 源码仓库：https://github.com/Gracetechvip/cdrive-cleaner

![概览](docs/screenshots/overview-light.png)

## ✨ 特性

- **一键清理低风险缓存**：临时文件、各类应用更新包、Codex 旧运行时、Playwright 内核、Edge/Chrome 缓存、Windows 更新与 NVIDIA 驱动更新缓存。
- **三色分级**：🟢 可自动清理 / 🟡 需人工判断 / 🔴 谨慎处理。橙、红项只提供“打开定位”，不会被自动删除。
- **安全**：白名单删除 + 默认移入回收站（可还原）+ 删除前二次确认；只删缓存，不碰文档/程序/系统文件。
- **空间分析**：按占用排序，逐个定位到资源管理器。
- **操作日志**：每次清理留档，可导出 CSV。
- **亮 / 暗主题**：一键切换并记住选择。
- **绿色单文件**：单个 exe，约 150 KB，免安装、完全离线、不上传任何数据。
- **便携友好**：配置/日志默认写 `%APPDATA%\CDiskCleaner`；放 `portable.flag` 则同目录绿色存储。

## 📥 下载 / 使用

1. 打开本仓库的 [Releases](../../releases) 页面，下载最新版 `CDiskCleaner.exe`（或 `.zip`）。
2. 双击运行（会弹一次 UAC 管理员确认，用于清理系统缓存；点“是”）。
3. 进入「清理」，默认已勾选绿色低风险项，点 **移入回收站** 或 **直接删除** 即可。

### 系统要求
- Windows 10 1903+ / Windows 11（自带 .NET Framework 4.x，无需安装运行库）。
- 32/64 位均可（AnyCPU）。

### 首次运行提示
未签名的 exe 可能触发 SmartScreen：“Windows 已保护你的电脑” → 点 **更多信息 → 仍要运行**。可对照 Release 里的 `SHA256SUMS.txt` 校验完整性。

## 🛠 从源码构建

无需安装 SDK，用 Windows 自带的 .NET Framework 编译器即可：

```powershell
pwsh ./build/build.ps1 -Version 2.0.0
# 产物：build/out/CDiskCleaner.exe
```

发布：打 tag `git tag v2.0.0 && git push --tags`，GitHub Actions 会自动编译并创建 Release（见 `.github/workflows/release.yml`）。

## 📁 项目结构

```
src/CDiskCleaner.cs     C# WinForms 主程序（自绘 UI）
src/app.manifest        requireAdministrator + dpiAware
build/build.ps1         构建脚本（本地/CI 共用）
docs/设计与分发方案.md    UI 设计与开源分发方案
docs/screenshots/       界面截图
.github/workflows/      CI：打 tag 自动发布 Release
```

## 🎨 设计

v2 界面追求“像真人做的 Windows 工具”：浅色优先、Fluent 蓝、细边框、数据表格、Segoe UI。详见 [docs/设计与分发方案.md](docs/设计与分发方案.md)。

<p><img src="docs/screenshots/app-icon.png" width="72" alt="app icon"></p>

<p>
<img src="docs/screenshots/clean-light.png" width="49%">
<img src="docs/screenshots/overview-dark.png" width="49%">
</p>

## 🤝 贡献

欢迎 Issue / PR。提交前请确保 `build/build.ps1` 能编译通过，并保持“只删可再生缓存、白名单、默认回收站”的安全底线。

## 📄 License

[MIT](LICENSE) © 2026 cdrive-cleaner contributors
