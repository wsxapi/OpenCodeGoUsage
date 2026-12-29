# 版本与回滚流程（稳定版 / 测试版）

本项目采用「稳定线 + 测试线」双线管理。GitHub 没有自动的“稳定一代 / 测试一代”概念，但通过 **分支 + 标签 + Release（预发布标记）+ 分支保护** 可以严格实现，并保证测试版不会破坏稳定版本体。

## 1. 两条线

| 线 | 分支 | 标签 | GitHub Release |
|---|---|---|---|
| 稳定线 | `main`（受保护） | `v1.0`、`v1.1`、`v1.2` … | 正式发布（不勾选 Pre-release） |
| 测试线 | `test` | `v1.1-test.1`、`v1.1-test.2` … | 预发布（勾选 Pre-release） |

- `main` 只保留经过验证的稳定版本；禁止直接推送、禁止强推、禁止删除。
- `test` 是当前测试迭代分支；所有未验证改动只放 `test` 或 `test/*` 分支。
- 稳定版标签（如 `v1.0`）和对应 Release 制品永不覆盖、永不删除；新稳定版使用新版本号新标签。

## 2. 正常迭代流程

1. 从最新稳定版创建/重置测试线：
   ```powershell
   git switch test
   git reset --hard v1.0
   ```
2. 在 `test` 上开发并测试；测试版本打测试标签（如 `v1.1-test.1`），发布为 Pre-release。
3. 发现测试版有问题：
   - 直接回滚测试线：`test` 重置回当前稳定标签（`v1.0` 或最新稳定标签）；
   - 稳定版 `main`、稳定标签和稳定 Release 完全不受影响；
   - 在新一轮测试线中结合问题修复，再发 `v1.1-test.2`。
4. 测试通过后，提交 Pull Request：`test` → `main`；确认差异和构建通过后合并。
5. 在合并后的 `main` 提交上打新稳定标签（如 `v1.1`），创建正式 Release（不要勾选 Pre-release）。
6. 然后从新的稳定版再开下一轮 `test`。

## 3. 测试版回滚命令

脚本：`scripts/rollback-test.ps1`

```powershell
# 只回滚本地 test 分支（回滚前会给当前 test 打备份标签 test-backup-时间）
powershell -ExecutionPolicy Bypass -File .\scripts\rollback-test.ps1 -StableTag v1.0

# 同时用 --force-with-lease 推送远端 test（不会影响 main 和任何稳定标签/Release）
powershell -ExecutionPolicy Bypass -File .\scripts\rollback-test.ps1 -StableTag v1.0 -Push
```

手动等价命令：

```powershell
git fetch --tags origin
git switch test
git tag test-backup-(Get-Date -Format yyyyMMdd-HHmmss)
git reset --hard v1.0
git push --force-with-lease origin test   # 仅更新 test 分支
```

## 4. 稳定版保护规则

仓库已对 `main` 开启分支保护：

- 变更只能通过 Pull Request 合并进入 `main`；
- 禁止直接推送、强推（force push）和删除分支；
- 测试版 `test` 无论如何重置/强制推送都不会改动 `main`；
- 稳定标签与 Release 不可变；出现改错时，回滚 `test` 或从稳定标签新开修复分支，不在旧稳定标签上覆盖。

## 5. 紧急修复

若稳定版本身需要修复：

1. 从稳定标签新开修复分支（如 `hotfix/v1.0.1`）或从 `main` 拉分支；
2. 修复并验证后通过 PR 合入 `main`；
3. 打新补丁标签 `v1.0.1` 并发布新的正式 Release；
4. 将修复同步到 `test`，避免下一测试版回退该修复。
