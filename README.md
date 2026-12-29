# OpenCodeGoUsage v1.0

OpenCode Go 额度查询 —— Windows 桌面程序（文件版本 `1.0.0.0`）。

本程序用于查看 OpenCode Go 套餐额度、用量统计、本机请求连通性、缓存命中、上下文窗口余量，并提供环境自检、会话风控与事件警告。程序为本地桌面工具，不代理、不修改模型请求，不绕过套餐或限额。

## 下载

- 单文件安装包：[release/OpenCodeGoUsage-Setup.exe](release/OpenCodeGoUsage-Setup.exe)
  - 适合直接安装使用：内置主程序、5 个 Python 助手脚本、README、使用文档、`OpenCodeGoUsage.manifest` 与 Python 3.8.10 双架构运行环境（x64 / x86，按系统自动释放匹配的一套）。
- 干净版目录包：[release/OpenCodeGoUsage-v1.0-clean.zip](release/OpenCodeGoUsage-v1.0-clean.zip)
  - 目录式脱敏发布包，需要本机已有 Python 3 运行环境。
- 完整说明文档：[使用文档.md](使用文档.md)
- 初始状态说明：[README-初始状态使用说明.md](README-初始状态使用说明.md)

## 主要功能

- 额度页：5 小时 / 每周 / 每月套餐额度、重置时间、全部时间 token、前三消耗模型、剩余 token 推算、缓存命中率、429 限流、最近 10 次请求连通性。
- 实际调用 / 按小时分布 / 缓存命中：按应用、模型、小时、天统计请求次数、成功失败、token 与缓存命中率。
- 窗口余量 / Token 曲线：上下文窗口占用、越线预警、被拒请求解析、输入输出与命中率复合分布图。
- 来源与留档 / 控制台日志 / 官方用量：来源审计、CSV 留档、网页日志导入、官方 v2 用量导出对账。
- 环境自检：API 密钥与额度接口、Python/助手脚本自动适配、客户端路径检查、一键监测、870K 自动压缩阈值写入、Claude 会话值轮换、账号档案。
- 会话风控：掉缓存风控（可自动中断/稳定测试/恢复继续）与独立的事件风控（绝不自动继续）。
- 事件警告：记录上游失败事件并显示会话，支持按事件/AI工具/会话/时间筛选，查看详情确认知悉、待确认保护、已确认自动覆写和手动删除。

轮换支持状态：Claude 支持轮换；Codex 暂未设置；OpenCode 不支持轮换。

## 目录结构

```text
OpenCodeGoUsage/
├─ src/                    # 脱敏源码与助手脚本
├─ runtime/                # Python 3.8.10 嵌入式运行环境压缩包（amd64 / win32）
├─ release/                # v1.0 发布制品（安装包、干净版 zip）
├─ README.md
├─ README-初始状态使用说明.md
├─ 使用文档.md
├─ build.ps1               # 从源码重新构建设置
└─ SHA256SUMS.txt
```

## 从源码构建

在 Windows PowerShell 中运行：

```powershell
.uild.ps1
```

依赖 Windows 自带 .NET Framework 4.x 的 `csc.exe`（默认使用 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）。构建输出写入 `build-output/`。


## 三代版本制度（测试版 / 正式版 / 回滚稳定版）

- 第 1 代 · 测试版（本地测试）：本地 `local-test-OpenCodeGoUsage` 工作区，基于回滚稳定版开发测试，不公开。
- 第 2 代 · 正式版（公开仓库）：`wsxapi/OpenCodeGoUsage`，公开可搜索、可下载，只接收测试通过的稳定版本。
- 第 3 代 · 回滚稳定版（私有仓库）：`wsxapi/OpenCodeGoUsage-rollback`，私有保存稳定基线，测试版不得破坏它。
- 详细规则、迭代流程与回滚命令见 [RELEASE_WORKFLOW.md](RELEASE_WORKFLOW.md)。

## 版本

- 版本：v1.0
- 程序/安装包文件版本：`1.0.0.0`
