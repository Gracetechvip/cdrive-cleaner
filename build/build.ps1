<#
    build.ps1 —— 本地与 GitHub Actions 共用的构建脚本
    用法： pwsh ./build/build.ps1 -Version 2.0.0
    产物： build/out/CDiskCleaner.exe （单文件绿色 exe）
    依赖： Windows 自带 .NET Framework 4.x 的 csc.exe（无需安装 SDK）
#>
param(
    [string]$Version = "2.0.0",
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'build\out' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$csc = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw "找不到 csc.exe，需要 .NET Framework 4.x（Windows 10/11 自带）。" }

$v = $Version.TrimStart('v')
if ($v -notmatch '^\d+\.\d+\.\d+') { $v = '2.0.0' }

$src = Join-Path $root 'src\CDiskCleaner.cs'
$man = Join-Path $root 'src\app.manifest'
$exe = Join-Path $OutDir 'CDiskCleaner.exe'
$vi  = Join-Path $OutDir 'VersionInfo.cs'

$viContent = @'
using System.Reflection;
[assembly: AssemblyVersion("__VER__")]
[assembly: AssemblyFileVersion("__VER__")]
[assembly: AssemblyTitle("C 盘清理专家")]
[assembly: AssemblyProduct("CDisk Cleaner")]
[assembly: AssemblyCompany("cdrive-cleaner contributors")]
[assembly: AssemblyDescription("绿色单文件 Windows C 盘清理工具")]
[assembly: AssemblyCopyright("MIT License")]
'@
$viContent = $viContent.Replace('__VER__', $v)
[System.IO.File]::WriteAllText($vi, $viContent, (New-Object System.Text.UTF8Encoding($true)))

$ico = Join-Path $root 'src\app.ico'
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+',
    "/win32manifest:$man", "/win32icon:$ico", "/resource:$ico,app.ico", "/out:$exe",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    $src, $vi
)
& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

foreach ($f in @('LICENSE','README.md')) {
    $p = Join-Path $root $f
    if (Test-Path $p) { Copy-Item $p $OutDir -Force }
}
Write-Host "已生成: $exe"
