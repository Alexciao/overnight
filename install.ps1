# Builds overnight, adds it to the user PATH and installs the Claude Code skill. Safe to run again after an update.
param([switch]$NoSkill, [switch]$NoPath)
$ErrorActionPreference = 'Stop'
if (Get-Process overnightw -ErrorAction SilentlyContinue) { throw 'Overnight mode is on. Run "overnight stop" first.' }
& "$PSScriptRoot\build.ps1"

if (-not $NoPath) {
  $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
  $path = [string]$key.GetValue('Path', '', 'DoNotExpandEnvironmentNames')
  if (($path -split ';').TrimEnd('\') -notcontains $PSScriptRoot) {
    $kind = if ($path) { $key.GetValueKind('Path') } else { 'ExpandString' }
    $key.SetValue('Path', (@($path.TrimEnd(';'), $PSScriptRoot) -ne '' -join ';'), $kind)
    # Setting any variable this way also tells Windows that the environment changed.
    [Environment]::SetEnvironmentVariable('OVERNIGHT_INSTALL', $null, 'User')
    "added to your PATH: $PSScriptRoot (open a new terminal)"
  } else { 'already in your PATH' }
  $key.Close()
}

if (-not $NoSkill -and (Test-Path "$HOME\.claude")) {
  $to = "$HOME\.claude\skills\overnight"
  New-Item -ItemType Directory -Force $to | Out-Null
  Copy-Item "$PSScriptRoot\skill\*" $to -Recurse -Force
  $file = "$to\SKILL.md"
  [IO.File]::WriteAllText($file, [IO.File]::ReadAllText($file).Replace('<OVERNIGHT_EXE>', "$PSScriptRoot\overnight.exe".Replace('\', '/')))
  "skill installed: $to"
}
