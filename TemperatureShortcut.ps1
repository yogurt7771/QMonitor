param([ValidateNotNullOrEmpty()][string]$Directory = (Join-Path $PSScriptRoot 'artifacts\app'))
$binary = (Resolve-Path -LiteralPath (Join-Path $Directory 'QMonitor.exe') -ErrorAction Stop).Path
$path = Join-Path (Split-Path $binary) 'QMonitor（含温度）.lnk'
if (Test-Path -LiteralPath $path) { return }
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
$link.TargetPath = $binary
$link.Arguments = '--sensors'
$link.WorkingDirectory = Split-Path $binary
$link.Save()
