# 涂装工坊桌面原生版

《战争雷霆》涂装制作桌面工具（Windows），原生 WinForms 外壳（C#）+ 自研 C++ / D3D11 内核，内置本地 Agent 控制接口。本仓库现已开源（GPL-3.0）。

## 下载

前往 **[Releases](../../releases)** 页面下载编译好的工具包：

- 最新版本：**v26**（2026-12-30）
- 下载文件：`LiveryWorkshop_v26_win.zip`

> 仓库存放源代码与说明文档；编译产物、运行时所需的载具模板与资源统一随 Releases 工具包发布，仓库不存放第三方模型或游戏原版素材。

## 功能特性

- 原生 Windows 桌面程序，不依赖浏览器/网页引擎运行
- 内置模型预览、贴图绘制、图层管理与皮肤导出（`.blk` + `.dds`）
- 载具模板与导出命名适配《战争雷霆》`UserSkins`
- 本地 Agent 控制接口（`native-2.0-v26`，150 个动作），支持 AI 辅助制作涂装
- v26 新增 3D 多视图 / 多槽位 / UV 岛约束正交投影与溢出审计，减少跨面碎片

## 目录结构

- `源码/shell/`：WinForms 外壳与 Agent 兼容层（C#）
- `源码/wtcore/`：C++ / D3D11 原生渲染与贴图内核
- `agent工具/默认涂装设计定向.md`：AI 涂装设计默认提示词（含零跨面碎片硬规则）
- `agent工具/Agent全功能说明_v26.md`：150 个 Agent 动作说明与调用顺序

> 运行时所需载具模板、车辆表等资源随 Releases 工具包分发，避免在源码仓库中提交游戏数据与第三方模型。

## 安装与使用

1. 在 Releases 页面下载 `LiveryWorkshop_v26_win.zip`；
2. 解压到任意目录；
3. 双击 `涂装工坊.exe` 启动；
4. 导出的皮肤文件夹放入游戏 `UserSkins` 目录即可使用。

### 系统要求

- Windows 10 / 11（64 位）
- 支持 Direct3D 11 的显卡

## 从源码编译

### 内核（wtcore）

```powershell
cd 源码\wtcore
.\build_core.bat core
```

### 外壳（shell）

```powershell
cd 源码\shell
powershell -ExecutionPolicy Bypass -File build_shell.ps1
```

编译产物为 `wtcore.dll` 与外壳 `exe`，把 `wtcore.dll` 与 Release 工具包中的 `data/` 等运行资源放到同一目录即可运行。需要本机装有 .NET Framework 的 C# 编译器与 C++ 构建工具链。

## 版本更新

完整更新记录与下载见 **[Releases](../../releases)**。

### v26（2026-12-30）

- Agent 动作新增至 150 个，版本串 `native-2.0-v26`
- 新增 `uv.islands3d`、`point.pickInfo`、`paint.project3d`、`texture.cleanupOutside`
- `texture.verify` 支持跨槽位 / 跨 UV 岛验证
- 3D 多视图、多槽位、UV 岛约束正交投影，导出前溢出审计 `spillPx=0`
- 默认涂装设计定向写入零跨面碎片硬规则（第 20、21 章）

## 反馈与贡献

- 遇到问题或有建议：请在本仓库 **[Issues](../../issues)** 提交，附上版本号、Windows 版本、复现步骤、涉及模型与截图/日志；
- 欢迎提交 Pull Request，提交前请先阅读 **[CONTRIBUTING.md](CONTRIBUTING.md)**。

## 许可证

本项目采用 **[GNU General Public License v3.0](LICENSE)**（GPL-3.0）开源：

- 你可以自由使用、修改、分发本软件；
- 分发本软件或其衍生作品时，必须保留版权与许可证声明，并以相同许可证开源对应源码；
- 本软件按“原样”提供，不附带任何担保。

Copyright (C) 2026 yyds1314x