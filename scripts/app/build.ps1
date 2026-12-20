$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$ico = Join-Path $dir 'agypilot.ico'
$out = Join-Path $dir 'AgyPilot.exe'
$files = Get-ChildItem -LiteralPath $dir -Filter '*.cs' | Where-Object { $_.Name -ne 'AgyPilot.cs' } | Select-Object -ExpandProperty FullName
& $csc /nologo /target:winexe /optimize+ /win32icon:$ico /out:$out /lib:$wpf `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll `
    /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /r:System.Web.Extensions.dll $files
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "Built $out"