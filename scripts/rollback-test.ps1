[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$StableTag,
    [switch]$Push
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot

function Invoke-Git {
    param([string[]]$GitArgs)
    & git -C $repoRoot @GitArgs
    if ($LASTEXITCODE -ne 0) { throw ("git failed: git " + ($GitArgs -join ' ')) }
}

$dirty = & git -C $repoRoot status --porcelain
if ($dirty) { throw '工作区有未提交改动，请先提交或清理后再回滚测试分支。' }

Invoke-Git @('fetch', '--tags', '--prune', 'origin') | Out-Null
& git -C $repoRoot rev-parse --verify --quiet ("refs/tags/" + $StableTag) | Out-Null
if ($LASTEXITCODE -ne 0) { throw ("找不到稳定标签：" + $StableTag) }

$current = (& git -C $repoRoot rev-parse --abbrev-ref HEAD).Trim()
if ($current -ne 'test') { Invoke-Git @('switch', 'test') | Out-Null }

$backupTag = 'test-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
Invoke-Git @('tag', $backupTag) | Out-Null
Invoke-Git @('reset', '--hard', $StableTag) | Out-Null

if ($Push) {
    Invoke-Git @('push', '--force-with-lease', 'origin', 'test') | Out-Null
    Invoke-Git @('push', 'origin', $backupTag) | Out-Null
}

Write-Host ("test 已回滚到稳定版 " + $StableTag + "；回滚前状态已备份为标签：" + $backupTag)
if (-not $Push) { Write-Host '仅本地回滚；加 -Push 才会用 --force-with-lease 更新远端 test（不会影响 main/稳定标签/Release）。' }
