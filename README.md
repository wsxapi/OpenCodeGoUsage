# OpenCodeGoUsage v1.0.7

OpenCode Go 额度查询 —— Windows 桌面程序（文件版本 `1.0.7.0`）。

本程序用于查看 OpenCode Go 套餐额度、用量统计、本机请求连通性、缓存命中、上下文窗口余量，并提供环境自检、会话风控与事件警告。程序为本地桌面工具，不代理、不修改模型请求，不绕过套餐或限额。

## 下载

- 单文件安装包：[release/OpenCodeGoUsage-Setup.exe](release/OpenCodeGoUsage-Setup.exe)
  - 适合直接安装使用：内置主程序、5 个 Python 助手脚本、README、使用文档、`OpenCodeGoUsage.manifest` 与 Python 3.8.10 双架构运行环境（x64 / x86，按系统自动释放匹配的一套）。
- 干净版目录包：[release/OpenCodeGoUsage-v1.0.7-clean.zip](release/OpenCodeGoUsage-v1.0.7-clean.zip)
  - 目录式脱敏发布包，需要本机已有 Python 3 运行环境。
- 完整说明文档：[使用文档.md](使用文档.md)
- 初始状态说明：[README-初始状态使用说明.md](README-初始状态使用说明.md)

## 主要功能

- 额度页：5 小时 / 每周 / 每月套餐额度、重置时间、全部时间 token、前三消耗模型、剩余 token 推算、缓存命中率、429 限流、最近 10 次请求连通性。每条额度下的「已消耗 token」统一合并 CC Switch 代理表 + Codex 本机会话日志 + OpenCode 桌面版记录（修复 5 小时 / 每周显示 `--`）。
- 实际调用 / 按小时分布 / 缓存命中：按应用、模型、小时、天统计请求次数、成功失败、token 与缓存命中率。
- 窗口余量 / Token 曲线：上下文窗口占用、越线预警、被拒请求解析；Token 曲线为「柱高=合计 token，柱内颜色=该段 token 实际缓存命中率档位（右侧颜色图例：紫 ≥99.9%、粉 99–99.9%、橙 95–99%、灰 90–95%、黄 <90%），蓝点在柱顶并标注 token 与平均命中率%」。查看天数支持即时筛选重绘与最新选择排队，取数并行化。
- 来源与留档 / 控制台日志 / 官方用量：来源审计、CSV 留档、网页日志导入、官方 v2 用量导出对账。
- 环境自检：API 密钥与额度接口、Python/助手脚本自动适配、客户端路径检查、一键监测、870K 自动压缩阈值写入、Claude 会话值轮换、账号档案。
- 会话风控：掉缓存风控（可自动尝试中断/稳定测试/恢复继续）与独立的事件风控（绝不自动继续）。Codex 监测/判定支持；自动中断为向 Codex/ChatGPT 窗口发送 Esc 的尽力而为方式，不能按会话定位，界面显示「中断已发送（未确认）」；中断后原会话若继续正常请求并连续 3 次 ≥94%，自动复核恢复「正常」。
- 事件警告：记录上游失败事件并显示会话，支持按事件/AI工具/会话/时间筛选，查看详情确认知悉、待确认保护、已确认自动覆写和手动删除。

轮换支持状态：Claude 支持轮换；Codex 暂未设置；OpenCode 不支持轮换。

## 目录结构

```text
OpenCodeGoUsage/
├─ src/                    # 脱敏源码与助手脚本
├─ runtime/                # Python 3.8.10 嵌入式运行环境压缩包（amd64 / win32）
├─ release/                # v1.0.7 发布制品（安装包、干净版 zip）
├─ README.md
├─ README-初始状态使用说明.md
├─ 使用文档.md
├─ build.ps1               # 从源码重新构建设置
└─ SHA256SUMS.txt
```

## 从源码构建

在 Windows PowerShell 中运行：

```powershell
.\build.ps1
```

依赖 Windows 自带 .NET Framework 4.x 的 `csc.exe`（默认使用 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）。构建输出写入 `build-output/`。


## 版本

- 版本：v1.0.7
- 程序/安装包文件版本：`1.0.7.0`
