# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)。

## [Unreleased]

## [2.0.0] - 2026-12-15
### Changed
- 全新 v2 UI：去 AI 味，改为浅色优先的真实 Windows 工具风格（Fluent 蓝、细边框、数据表格、Segoe UI）。
- 概览改为分段占用条 + 迷你统计卡；清理页改为分组数据表格。
- 新增亮色 / 暗色一键切换（记住选择）。

### Added
- 开源发布：MIT License、README、CHANGELOG、GitHub Actions 自动构建与 Release。
- 配置与日志默认存放于 `%APPDATA%\CDiskCleaner`（支持 `portable.flag` 便携模式）。
- 全新应用图标（蓝底白 C + 绿勾，多尺寸 .ico，嵌入 exe 资源与窗口/任务栏），源码 `src/make_icon.py` 可复现。

## [1.0.0]
### Added
- 初版：扫描 C 盘并三色分级，一键低风险清理（临时文件、更新包缓存、开发缓存、浏览器缓存、系统更新缓存），移入回收站 / 直接删除，操作日志。
