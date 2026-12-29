[CmdletBinding()]
param(
    [string]$CscPath = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$src = Join-Path $root 'src'
$runtime = Join-Path $root 'runtime'
$out = Join-Path $root 'build-output'
$clean = Join-Path $out 'dist-clean'
$installerDir = Join-Path $out 'dist-installer'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'

if (Test-Path -LiteralPath $out) { [System.IO.Directory]::Delete($out, $true) }
[void](New-Item -ItemType Directory -Path $clean -Force)
[void](New-Item -ItemType Directory -Path $installerDir -Force)

$csc = if ($CscPath) { $CscPath } else { Join-Path $fw 'csc.exe' }
if (-not (Test-Path -LiteralPath $csc)) { throw ("csc.exe not found: " + $csc) }

$fxRefs = @(
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    ('/r:' + (Join-Path $fw 'System.Windows.Forms.DataVisualization.dll'))
)

# 1) 准备干净版目录内容
foreach ($name in @('ccswitch-claude-calls.py','ccswitch-doctor.py','ccswitch-find-key.py','fix-opencode-session.py','fix-codex-session.py','OpenCodeGoUsage.manifest')) {
    Copy-Item -LiteralPath (Join-Path $src $name) -Destination (Join-Path $clean $name) -Force
}
Copy-Item -LiteralPath (Join-Path $root 'README-初始状态使用说明.md') -Destination (Join-Path $clean 'README-初始状态使用说明.md') -Force
Copy-Item -LiteralPath (Join-Path $root '使用文档.md') -Destination (Join-Path $clean '使用文档.md') -Force

# 2) 构建干净版 exe
$cleanExe = Join-Path $clean 'OpenCodeGoUsage.exe'
$cleanArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+') + $fxRefs
$iconPath = Join-Path $src 'opencode-go-usage.ico'
$manifestPath = Join-Path $src 'OpenCodeGoUsage.manifest'
$cleanArgs += ("/win32icon:" + $iconPath)
$cleanArgs += ("/win32manifest:" + $manifestPath)
$cleanArgs += ("/out:" + $cleanExe)
$cleanArgs += (Join-Path $src 'OpenCodeGoUsage.cs')
& $csc @cleanArgs
if ($LASTEXITCODE -ne 0) { throw 'clean exe compile failed' }

# 3) 构建单文件安装包
$setupExe = Join-Path $installerDir 'OpenCodeGoUsage-Setup.exe'
$setupArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+') + $fxRefs
$setupArgs += '/r:System.IO.Compression.dll'
$setupArgs += ('/r:' + (Join-Path $fw 'System.IO.Compression.FileSystem.dll'))
$setupArgs += ("/win32icon:" + $iconPath)
$setupArgs += ("/win32manifest:" + $manifestPath)
$setupArgs += ("/out:" + $setupExe)
$setupArgs += ("/resource:" + $cleanExe + ",payload_program")
$setupArgs += ("/resource:" + (Join-Path $clean 'ccswitch-claude-calls.py') + ",payload_calls")
$setupArgs += ("/resource:" + (Join-Path $clean 'ccswitch-doctor.py') + ",payload_doctor")
$setupArgs += ("/resource:" + (Join-Path $clean 'ccswitch-find-key.py') + ",payload_findkey")
$setupArgs += ("/resource:" + (Join-Path $clean 'fix-opencode-session.py') + ",payload_fixoc")
$setupArgs += ("/resource:" + (Join-Path $clean 'fix-codex-session.py') + ",payload_fixcodex")
$setupArgs += ("/resource:" + $manifestPath + ",payload_manifest")
$setupArgs += ("/resource:" + (Join-Path $root 'README-初始状态使用说明.md') + ",payload_readme")
$setupArgs += ("/resource:" + (Join-Path $root '使用文档.md') + ",payload_manual")
$setupArgs += ("/resource:" + (Join-Path $runtime 'python-3.8.10-embed-amd64.zip') + ",payload_runtime_x64")
$setupArgs += ("/resource:" + (Join-Path $runtime 'python-3.8.10-embed-win32.zip') + ",payload_runtime_x86")
$setupArgs += (Join-Path $src 'OpenCodeGoUsageSetup.cs')
& $csc @setupArgs
if ($LASTEXITCODE -ne 0) { throw 'setup exe compile failed' }

Get-ChildItem -LiteralPath $out -Recurse -File | Select-Object FullName, Length, @{n='LastWriteTime';e={$_.LastWriteTime.ToString('yyyy.MM.dd HH:mm:ss')}} | Format-Table -AutoSize