#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [switch]$Remove,
    [ValidateNotNullOrEmpty()][string]$Directory = (Join-Path $PSScriptRoot 'artifacts\app')
)
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$sid = $identity.User.Value
$programFiles = [Environment]::GetFolderPath('ProgramFiles')
trap {
    $report = Join-Path $programFiles 'QMonitor-Startup-Error.log'
    [IO.File]::WriteAllText($report,($_ | Out-String) + $_.ScriptStackTrace)
    exit 1
}
$base = Join-Path $programFiles 'QMonitor'
$target = Join-Path $base 'Sensors'
$reader = Join-Path $target 'QMonitor.Sensors.exe'
$source = Join-Path $PSScriptRoot 'artifacts\reader'
$service = New-Object -ComObject Schedule.Service
$service.Connect()
$root = $service.GetFolder('\')
$tasks = @('QMonitor Login','QMonitor Sensors')
$existing = @($root.GetTasks(1) | Where-Object Name -In $tasks)
$description = "QMonitor desktop monitoring for $sid"
if ($Remove) {
    foreach ($item in $existing) {
        if ($item.Definition.RegistrationInfo.Description -ne $description) {
            throw "Unexpected task owner: $($item.Name)"
        }
    }
    foreach ($item in $existing) {
        if ($item.Name -eq 'QMonitor Sensors' -and $item.State -eq 4) { $item.Stop(0) }
        $root.DeleteTask($item.Name,0)
    }
    # Keep the protected binaries. They have no trigger or auto-start mechanism.
    return
}
if ($existing.Count) { throw 'An existing QMonitor task must be reviewed before setup.' }
$app = Join-Path $Directory 'QMonitor.exe'
if (!(Test-Path -LiteralPath $app -PathType Leaf)) { throw 'Deploy the desktop app first.' }
$app = (Get-Item -LiteralPath $app).FullName
if (!(Test-Path -LiteralPath (Join-Path $source 'QMonitor.Sensors.exe'))) { throw 'Build the sensor reader first.' }

# Install only the published reader and dependencies. Never execute a user-writable
# desktop app or script in the privileged task.
$files = @(Get-ChildItem -LiteralPath $source -File | Where-Object Extension -In '.exe','.dll','.json')
if (!(Test-Path -LiteralPath $base)) {
    $null = New-Item -ItemType Directory -Path $base
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;GRGX;;;BU)')
    Set-Acl -LiteralPath $base -AclObject $acl
    $null = New-Item -ItemType Directory -Path $target
    foreach ($file in $files) {
        [IO.File]::WriteAllBytes((Join-Path $target $file.Name),[IO.File]::ReadAllBytes($file.FullName))
    }
    foreach ($item in @($target) + @(Get-ChildItem -LiteralPath $target -File | Select-Object -ExpandProperty FullName)) {
        $childAcl = Get-Acl -LiteralPath $item
        $childAcl.SetOwner([Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))
        Set-Acl -LiteralPath $item -AclObject $childAcl
    }
}
foreach ($path in @($base,$target) + @(Get-ChildItem -LiteralPath $target -Force | Select-Object -ExpandProperty FullName)) {
    $entry = Get-Item -LiteralPath $path -Force
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
    $acl = Get-Acl -LiteralPath $entry.FullName
    if ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin 'S-1-5-32-544','S-1-5-18') {
        throw "Untrusted owner: $path"
    }
    foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference.Value -notin 'S-1-5-32-544','S-1-5-18' -and
            ($rule.FileSystemRights -band [Security.AccessControl.FileSystemRights]'Write,Delete,DeleteSubdirectoriesAndFiles,ChangePermissions,TakeOwnership')) {
            throw "Untrusted write access: $path"
        }
    }
}
if (@(Get-ChildItem -LiteralPath $target -Force).Count -ne $files.Count) { throw 'Unexpected sensor reader files.' }
foreach ($file in $files) {
    if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath (Join-Path $target $file.Name)).Hash) {
        throw "Sensor reader mismatch: $($file.Name)"
    }
}

function Register-QMonitorTask([bool]$sensors) {
    $definition = $service.NewTask(0)
    $definition.RegistrationInfo.Description = $description
    $definition.Principal.UserId = $sid
    $definition.Principal.LogonType = 3 # Interactive token, never store a password
    $definition.Principal.RunLevel = [int]$sensors
    $settings = $definition.Settings
    $settings.AllowDemandStart = $true
    $settings.MultipleInstances = 2 # IgnoreNew
    $settings.ExecutionTimeLimit = 'PT0S'
    $settings.DisallowStartIfOnBatteries = $false
    $settings.StopIfGoingOnBatteries = $false
    $action = $definition.Actions.Create(0)
    if ($sensors) {
        $name = 'QMonitor Sensors'
        $action.Path = $reader
        $action.WorkingDirectory = $target
    } else {
        $name = 'QMonitor Login'
        $trigger = $definition.Triggers.Create(9)
        $trigger.UserId = $sid
        $trigger.Delay = 'PT8S'
        $action.Path = $app
        $action.WorkingDirectory = Split-Path $app
        $action.Arguments = '--sensors'
    }
    # Owner is Administrators. The unelevated user can read/run but not modify the task.
    $security = "O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;$sid)"
    $null = $root.RegisterTaskDefinition($name,$definition,18,$sid,$null,3,$security)
}
Register-QMonitorTask $true
try { Register-QMonitorTask $false }
catch { $root.DeleteTask('QMonitor Sensors',0); throw }
