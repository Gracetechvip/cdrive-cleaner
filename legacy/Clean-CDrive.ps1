<#
.SYNOPSIS
  C 盘低风险清理工具（Windows / PowerShell）

.DESCRIPTION
  只清理可再生的缓存类文件，绝不删除用户文档、程序本体和系统文件。
  默认仅“扫描预览”，加 -Execute 才真正删除。每次运行都会写日志。

.PARAMETER Categories
  要处理的类别，可多选：Temp, UpdateCaches, DevCaches, BrowserCaches, RecycleBin, All
  默认：Temp, UpdateCaches, DevCaches

.PARAMETER Execute
  真正执行删除。不加此参数时只扫描并显示将释放的空间（安全预览）。

.EXAMPLE
  预览默认的三大类：
    powershell -ExecutionPolicy Bypass -File .\Clean-CDrive.ps1
.EXAMPLE
  清理全部低风险类别（含浏览器缓存、回收站）：
    powershell -ExecutionPolicy Bypass -File .\Clean-CDrive.ps1 -Categories All -Execute
.EXAMPLE
  只清临时文件：
    powershell -ExecutionPolicy Bypass -File .\Clean-CDrive.ps1 -Categories Temp -Execute
#>
[CmdletBinding()]
param(
  [string[]]$Categories = @('Temp','UpdateCaches','DevCaches'),
  [switch]$Execute
)

$ErrorActionPreference = 'SilentlyContinue'
$Script:LogLines = New-Object System.Collections.Generic.List[string]
function Write-Log([string]$msg){
  Write-Host $msg
  $Script:LogLines.Add($msg)
}

# ---------- 环境 ----------
$USERPROFILE = $env:USERPROFILE
$LOCALAPPDATA = $env:LOCALAPPDATA
$APPDATA = $env:APPDATA
$TEMP = $env:TEMP
$WINDIR = $env:WINDIR

# 判断是否管理员（失败则按非管理员处理）
$isAdmin = $false
try {
  $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
} catch { $isAdmin = $false }

# 允许删除的根目录白名单（严格限制，防止误删）
$AllowedRoots = @(
  $USERPROFILE,
  (Join-Path $WINDIR 'Temp'),
  (Join-Path $WINDIR 'SoftwareDistribution\Download'),
  'C:\ProgramData\NVIDIA Corporation'
)
$Protected = @(
  ($USERPROFILE.TrimEnd('\')),
  'C:\', 'C:\Windows', 'C:\Program Files', 'C:\Program Files (x86)', 'C:\ProgramData',
  (Join-Path $USERPROFILE 'Desktop'), (Join-Path $USERPROFILE 'Documents'),
  (Join-Path $USERPROFILE 'Downloads'), (Join-Path $USERPROFILE 'AppData')
)

function Get-PathSize([string]$p){
  if(-not (Test-Path -LiteralPath $p)){ return 0 }
  $item = Get-Item -LiteralPath $p -Force
  if($item.PSIsContainer){
    $s = (Get-ChildItem -LiteralPath $p -Recurse -Force -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
    if($s){ return [int64]$s } else { return 0 }
  } else {
    return [int64]$item.Length
  }
}
function Format-Size([int64]$b){
  if($b -ge 1GB){ return ('{0:N2} GB' -f ($b/1GB)) }
  elseif($b -ge 1MB){ return ('{0:N1} MB' -f ($b/1MB)) }
  elseif($b -ge 1KB){ return ('{0:N0} KB' -f ($b/1KB)) }
  else { return "$b B" }
}
function Test-SafePath([string]$p){
  $full = [System.IO.Path]::GetFullPath($p).TrimEnd('\')
  foreach($prot in $Protected){
    if($full -eq ($prot.TrimEnd('\'))) { return $false }
  }
  foreach($root in $AllowedRoots){
    $r = [System.IO.Path]::GetFullPath($root).TrimEnd('\')
    if($full -eq $r) { return $true }
    if($full.StartsWith($r + '\', [System.StringComparison]::OrdinalIgnoreCase)) { return $true }
  }
  return $false
}

# ---------- 目标收集 ----------
# 每个目标: @{ Path; Mode = 'Dir' | 'Contents'; Desc; Admin=[bool] }
function Get-Targets([string]$cat){
  $list = New-Object System.Collections.Generic.List[object]
  switch($cat){

    'Temp' {
      $list.Add(@{ Path=$TEMP; Mode='Contents'; Desc='用户临时目录 %TEMP%'; Admin=$false })
      $list.Add(@{ Path=(Join-Path $LOCALAPPDATA 'CrashDumps'); Mode='Contents'; Desc='崩溃转储 CrashDumps'; Admin=$false })
      $list.Add(@{ Path=(Join-Path $WINDIR 'Temp'); Mode='Contents'; Desc='系统临时目录 Windows\Temp'; Admin=$true })
    }

    'UpdateCaches' {
      # 各客户端 electron-updater 下载的更新包（*updater 目录内容）
      Get-ChildItem -LiteralPath $LOCALAPPDATA -Directory -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like '*updater*' } |
        ForEach-Object {
          if((Get-PathSize $_.FullName) -gt 5MB){
            $list.Add(@{ Path=$_.FullName; Mode='Contents'; Desc=("更新包缓存 {0}" -f $_.Name); Admin=$false })
          }
        }
      # Windows 更新下载缓存
      $list.Add(@{ Path=(Join-Path $WINDIR 'SoftwareDistribution\Download'); Mode='Contents'; Desc='Windows 更新下载缓存'; Admin=$true })
      # NVIDIA 驱动更新包
      $list.Add(@{ Path='C:\ProgramData\NVIDIA Corporation\NVIDIA App\UpdateFramework'; Mode='Contents'; Desc='NVIDIA App 驱动更新包'; Admin=$true })
      $list.Add(@{ Path='C:\ProgramData\NVIDIA Corporation\Downloader'; Mode='Contents'; Desc='NVIDIA 下载器缓存'; Admin=$true })
    }

    'DevCaches' {
      $rt = Join-Path $USERPROFILE '.cache\codex-runtimes'
      if(Test-Path -LiteralPath $rt){
        Get-ChildItem -LiteralPath $rt -Directory -Force -ErrorAction SilentlyContinue |
          Where-Object { $_.Name -like 'codex-primary-runtime.previous-*' -or $_.Name -like 'codex-runtime-install-*' } |
          ForEach-Object { $list.Add(@{ Path=$_.FullName; Mode='Dir'; Desc=("Codex 旧运行时 {0}" -f $_.Name.Substring(0,[Math]::Min(30,$_.Name.Length))); Admin=$false }) }
      }
      $list.Add(@{ Path=(Join-Path $LOCALAPPDATA 'npm-cache'); Mode='Contents'; Desc='npm 缓存'; Admin=$false })
      $list.Add(@{ Path=(Join-Path $LOCALAPPDATA 'pnpm-cache'); Mode='Contents'; Desc='pnpm 缓存'; Admin=$false })
    }

    'BrowserCaches' {
      $browserRoots = @(
        @{ Root=(Join-Path $LOCALAPPDATA 'Microsoft\Edge\User Data'); Name='Edge' },
        @{ Root=(Join-Path $LOCALAPPDATA 'Google\Chrome\User Data'); Name='Chrome' }
      )
      $cacheLeafs = @('Cache','Code Cache','GPUCache','Service Worker\CacheStorage')
      foreach($b in $browserRoots){
        if(-not (Test-Path -LiteralPath $b.Root)){ continue }
        Get-ChildItem -LiteralPath $b.Root -Directory -Force -ErrorAction SilentlyContinue |
          Where-Object { $_.Name -eq 'Default' -or $_.Name -like 'Profile *' } |
          ForEach-Object {
            foreach($leaf in $cacheLeafs){
              $cp = Join-Path $_.FullName $leaf
              if(Test-Path -LiteralPath $cp){
                $list.Add(@{ Path=$cp; Mode='Contents'; Desc=("{0} 缓存 {1}\{2}" -f $b.Name, $_.Name, $leaf); Admin=$false })
              }
            }
          }
      }
    }

    'RecycleBin' {
      $list.Add(@{ Path='__RECYCLEBIN__'; Mode='Special'; Desc='清空回收站'; Admin=$false })
    }
  }
  return $list
}

# ---------- 预演 ----------
$valid = @('Temp','UpdateCaches','DevCaches','BrowserCaches','RecycleBin','All')
$selected = @()
foreach($c in (($Categories -join ',') -split ',')){
  $c = $c.Trim()
  if([string]::IsNullOrWhiteSpace($c)){ continue }
  if($valid -notcontains $c){ Write-Host ("Ignoring unknown category: {0}" -f $c); continue }
  if($c -eq 'All'){ $selected = @('Temp','UpdateCaches','DevCaches','BrowserCaches','RecycleBin'); continue }
  if($selected -notcontains $c){ $selected += $c }
}

Write-Log "================ C盘清理工具 $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') ================"
Write-Log ("模式: {0}    管理员: {1}" -f ($(if($Execute){'执行删除'}else{'预览(不改动)'}), $isAdmin))
Write-Log ("类别: {0}" -f ($selected -join ', '))

$driveBeforeUsed = [int64](Get-PSDrive C).Used
$driveBeforeFree = [int64](Get-PSDrive C).Free
Write-Log ("C盘 当前: 已用 {0} / 可用 {1}" -f (Format-Size $driveBeforeUsed), (Format-Size $driveBeforeFree))
Write-Log ""

$plan = New-Object System.Collections.Generic.List[object]
foreach($cat in $selected){
  Write-Log ("---- [{0}] ----" -f $cat)
  $targets = Get-Targets $cat
  if(-not $targets -or $targets.Count -eq 0){ Write-Log "  (无匹配项)"; continue }
  foreach($t in $targets){
    if($t.Mode -eq 'Special'){ $plan.Add($t); continue }
    if(-not (Test-Path -LiteralPath $t.Path)){ continue }
    if(-not (Test-SafePath $t.Path)){ Write-Log ("  [跳过-不在白名单] {0}" -f $t.Path); continue }
    $t.Size = Get-PathSize $t.Path
    if($t.Size -le 0){ continue }
    if($t.Admin -and -not $isAdmin){ Write-Log ("  [需管理员-跳过] {0}  ({1})" -f $t.Desc, (Format-Size $t.Size)); continue }
    $plan.Add($t)
    Write-Log ("  {0,-45} {1,10}" -f $t.Desc, (Format-Size $t.Size))
  }
}

$totalPlan = 0
foreach($t in $plan){ if($t.Mode -ne 'Special' -and $t.Size){ $totalPlan += $t.Size } }
Write-Log ""
Write-Log ("预计可释放（合计）: {0}" -f (Format-Size $totalPlan))

if(-not $Execute){
  Write-Log ""
  Write-Log "以上为预览。确认无误后，加 -Execute 参数即可真正删除（建议关闭相关程序以获得最大释放）。"
} else {
  Write-Log ""
  Write-Log "开始执行清理..."
  $freed = 0; $okCount = 0; $failCount = 0
  foreach($t in $plan){
    if($t.Mode -eq 'Special'){
      try { Clear-RecycleBin -Force -ErrorAction SilentlyContinue; Write-Log "  回收站已清空"; $okCount++ } catch { Write-Log ("  回收站清空失败: {0}" -f $_.Exception.Message); $failCount++ }
      continue
    }
    $before = $t.Size
    try {
      if($t.Mode -eq 'Dir'){
        Remove-Item -LiteralPath $t.Path -Recurse -Force -ErrorAction Stop
      } else {
        Get-ChildItem -LiteralPath $t.Path -Force -ErrorAction SilentlyContinue |
          Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
      }
    } catch { }
    $after = if(Test-Path -LiteralPath $t.Path){ Get-PathSize $t.Path } else { 0 }
    $delta = [int64]($before - $after)
    if($delta -lt 0){ $delta = 0 }
    $freed += $delta
    if($delta -gt 0){ $okCount++; Write-Log ("  ✓ {0,-45} 释放 {1}" -f $t.Desc, (Format-Size $delta)) }
    else { $failCount++; Write-Log ("  ! {0,-45} 未释放(可能被占用)" -f $t.Desc) }
  }
  $driveAfter = Get-PSDrive C
  Write-Log ""
  Write-Log ("本次释放约: {0}    成功项:{1}  未释放项:{2}" -f (Format-Size $freed), $okCount, $failCount)
  Write-Log ("C盘 现在: 已用 {0} / 可用 {1}" -f (Format-Size $driveAfter.Used), (Format-Size $driveAfter.Free))
  Write-Log ("可用空间变化: {0} -> {1}" -f (Format-Size $driveBefore.Free), (Format-Size $driveAfter.Free))
}

# ---------- 写日志 ----------
$logDir = Join-Path $PSScriptRoot 'logs'
if(-not (Test-Path $logDir)){ New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
$logFile = Join-Path $logDir ("clean_{0}.log" -f (Get-Date -Format 'yyyyMMdd_HHmmss'))
$Script:LogLines -join "`r`n" | Out-File -FilePath $logFile -Encoding utf8
Write-Log ("日志已保存: {0}" -f $logFile)
