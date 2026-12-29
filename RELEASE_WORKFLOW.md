# 三代版本制度（测试版 / 正式版 / 回滚稳定版）

本项目采用严格的三代制。每个程序仓库都必须同时具备以下三代，各自承担不同职责，互不覆盖。

## 1. 三代定义

| 代号 | 名称 | 载体 | 可见性 | 职责 |
|---|---|---|---|---|
| 第 1 代（最新） | 测试版（本地测试） | 本地工作区 `<项目>-local-test` 的 `test` 分支 | 仅本机，不公开、不推送测试分支 | 基于回滚稳定版开发测试；可反复试错、回滚、重来 |
| 第 2 代 | 正式版 | 公开仓库 `wsxapi/<项目>`，稳定分支 `main` + 正式标签/Release | 公开，可被搜索到、可下载 | 只接收测试通过并验证的版本 |
| 第 3 代 | 回滚稳定版 | 私有仓库 `wsxapi/<项目>-rollback`，稳定分支 `main` + 稳定标签 | 私有，不公开、不被搜索/下载 | 保存所有已发布的稳定基线；测试版只能基于它克隆开发，不得写坏它 |

当前项目对应：

- 第 1 代（本地测试）：`<本地项目目录>\local-test-OpenCodeGoUsage`，`test` 分支，基于回滚版 `v1.0`
- 第 2 代（正式版）：https://github.com/wsxapi/OpenCodeGoUsage （PUBLIC）
- 第 3 代（回滚稳定版）：https://github.com/wsxapi/OpenCodeGoUsage-rollback （PRIVATE）

## 2. 三代之间的流转规则

### 第 1 代：测试版（本地测试）

1. 从第 3 代私有回滚仓库克隆/更新本地测试工作区；测试分支从当前回滚稳定标签（如 `v1.0`）创建。
2. 所有新功能、实验性改动、修复都只在**本地测试工作区**进行，不向公开正式仓库推送 `test` 分支。
3. 测试出错：直接把本地 `test` 重置回回滚稳定标签，或用 `scripts/rollback-test.ps1` 回滚；测试工作区的失败不会影响正式版，也不会损坏回滚稳定版。
4. 测试通过后，才进入“转正式版”流程。

### 第 2 代：正式版（公开仓库）

- 只通过 Pull Request 合入已验证的测试结果；`main` 分支开启保护：要求 PR、禁止强推、禁止删除、管理员同样受限。
- 测试通过后，在公开仓库创建新版本标签（如 `v1.1`）和正式 Release（不勾选 Pre-release），上传安装包/干净版等发布文件。
- 公开仓库历史稳定标签与 Release 永不覆盖、永不删除。
- `v1.0` 为初始正式版：https://github.com/wsxapi/OpenCodeGoUsage/releases/tag/v1.0

### 第 3 代：回滚稳定版（私有仓库）

- 私有仓库 `wsxapi/<项目>-rollback` 不公开：其他人看不到、搜索不到、下载不到。
- 保存每一代正式版对应的稳定源码、运行环境、标签和制品，作为随时可回溯的稳定基线。
- 测试版开发只能以它为基地克隆，不得向它的 `main` 分支推送测试代码。
- 私有仓库仅所有者可见；如 GitHub 套餐支持，也开启 `main` 分支保护；本账号当前免费计划对私有仓库开启分支保护会被 GitHub 以 403 拒绝，因此通过以下约束保护回滚稳定版：
  1. 本地测试工作区将回滚仓库的 push URL 设为 `DISABLED`，测试版无法从本机推送进去；
  2. 测试版只在本地测试工作区和公开正式仓库的临时 PR 分支流转，不向回滚仓库推送测试分支；
  3. 只有正式版发布后，才由受控的稳定同步步骤把稳定提交/标签/制品同步到回滚仓库。
- 每次正式版发布后，将正式版的稳定提交/标签/制品同步到回滚仓库，形成新的回滚稳定版；旧稳定标签继续保留。

## 3. 一次完整迭代流程

1. 在本地测试工作区同步回滚稳定版：
   ```powershell
   git switch test
   git fetch rollback --tags
   git reset --hard v1.0
   ```
2. 在本地测试版开发、调试、构建；测试版标签命名为 `v1.1-test.1`、`v1.1-test.2` …（只保留在本地或预发布，不作为正式版）。
3. 测试失败：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\rollback-test.ps1 -StableTag v1.0
   ```
   自动给失败测试状态打备份标签 `test-backup-时间`，并把本地 `test` 重置回稳定版；正式版和回滚稳定版不受影响。
4. 测试通过后，把测试提交推送到公开仓库的临时分支并开 PR 合入 `main`，审核/构建通过后合并：
   ```powershell
   git push origin test:release/v1.1
   gh pr create --repo wsxapi/OpenCodeGoUsage --base main --head release/v1.1 --title "Release v1.1"
   # 检查通过后合并 PR
   ```
5. 在公开仓库 `main` 打稳定标签并发布正式 Release：
   ```powershell
   git tag -a v1.1 -m "OpenCodeGoUsage v1.1"
   git push origin v1.1
   gh release create v1.1 <安装包> <干净版zip> --repo wsxapi/OpenCodeGoUsage --title "OpenCodeGoUsage v1.1" --latest
   ```
6. 同步稳定版到私有回滚仓库（将同样的源码/文档/标签/制品提交到回滚仓库 `main` 和标签 `v1.1`，旧标签保留），使第 3 代重新成为最新稳定基线。
7. 再从新的回滚稳定标签克隆下一轮本地测试版，继续“测试 → 稳定 → 正式 → 回滚”循环。

## 4. 回滚脚本

脚本：`scripts/rollback-test.ps1`（用于本地测试工作区）

```powershell
# 只回滚本地 test 分支到稳定标签，并自动创建 test-backup-* 备份标签
powershell -ExecutionPolicy Bypass -File .\scripts\rollback-test.ps1 -StableTag v1.0

# 如果本地测试工作区配置了独立测试远端，可加 -Push 用 --force-with-lease 更新测试远端
powershell -ExecutionPolicy Bypass -File .\scripts\rollback-test.ps1 -StableTag v1.0 -Push
```

安全约束：回滚只作用于本地 `test` 分支（或测试远端），**永不触碰**公开正式仓库 `main`、正式稳定标签/Release，以及私有回滚仓库。

## 5. 后续新仓库统一采用三代制

以后每个项目都按相同规则建立：

- 公开正式仓库：`wsxapi/<项目>`（public）
- 私有回滚仓库：`wsxapi/<项目>-rollback`（private）
- 本地测试工作区：`<本地项目目录>/local-test-<项目>`（`test` 分支从回滚稳定标签创建）

新建仓库时同步复制本文件与 `scripts/rollback-test.ps1`；公开正式仓库必须启用 `main` 分支保护，私有回滚仓库优先启用保护（套餐不支持时按第 3 代约束执行），并把本地测试工作区对回滚仓库的 push URL 设为 `DISABLED`。

## 6. 隐私门禁（开发与发布准则，不写入成品说明）

- 本文件与 `scripts/privacy-gate.py`、`scripts/rollback-test.ps1` 仅保存在私有回滚仓库和本地测试工作区，不放入公开正式仓库。
- 隐私门禁准则：在打包、上传、git push 之前必须通过 `scripts/privacy-gate.py`；检查目标文件与压缩包不含本机 API 密钥、账号、历史日志或事件数据，未通过则禁止打包、上传和推送。
- 上述表述只作为开发准则、门禁脚本的检查条件和输出，不写进程序界面、安装器文案、使用文档、README 或公开 GitHub Release 描述。
- 检查示例：
  ```powershell
  python scripts/privacy-gate.py .
  python scripts/privacy-gate.py release
  ```
- 本地仓库可安装 `.git/hooks/pre-push` 调用该脚本（hook 不随仓库提交）；发布上传前也先运行脚本并用退出码 0 确认通过。
