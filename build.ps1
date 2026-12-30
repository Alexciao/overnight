# Builds overnight.exe and overnightw.exe with the compiler that comes with Windows.
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $csc = "$fw\csc.exe"
$src = 'core.cs', 'hardware.cs', 'lights.cs', 'cards.cs', 'layout.cs', 'parts.cs', 'draw.cs', 'help.cs', 'commands.cs', 'apply.cs', 'program.cs' | ForEach-Object { "$PSScriptRoot\$_" }
foreach ($b in @('exe', 'overnight.exe'), @('winexe', 'overnightw.exe')) {
  & $csc /nologo /optimize /warnaserror- /nowarn:0618,0649 "/target:$($b[0])" "/out:$PSScriptRoot\$($b[1])" /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll "/lib:$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll $src
  if ($LASTEXITCODE) { throw "$($b[1]) was not built (is the mode running?)" }
}
'built'
