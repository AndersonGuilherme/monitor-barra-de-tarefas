param([switch]$Testar)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
& (Join-Path $PSScriptRoot 'preparar-dependencias.ps1')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Instale o .NET Framework 4.7.2 ou superior em Windows x64.' }
$references = @('/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Management.dll', '/r:System.Web.Extensions.dll', '/r:Microsoft.CSharp.dll', '/r:System.Security.dll', '/r:vendor\LibreHardwareMonitor\LibreHardwareMonitorLib.dll')
& $csc /nologo /target:winexe /platform:x64 /optimize+ /win32icon:monitor.ico /out:TaskbarMonitor.preview.exe @references TaskbarMeter.cs MonitorUI.cs MonitorDetails.cs InicializacaoAutomatica.cs GitHubUpdates.cs AssemblyInfo.cs
if ($LASTEXITCODE -ne 0) { throw 'Compilação falhou.' }
if ($Testar) {
 & $csc /nologo /target:exe /main:MonitorChecks /platform:x64 /out:MonitorChecks.exe @references TaskbarMeter.cs MonitorUI.cs MonitorDetails.cs InicializacaoAutomatica.cs GitHubUpdates.cs MonitorChecks.cs
 if ($LASTEXITCODE -ne 0) { throw 'Compilação dos testes falhou.' }
 Copy-Item -LiteralPath TaskbarMonitor.exe.config -Destination MonitorChecks.exe.config -Force
 & .\MonitorChecks.exe
 if ($LASTEXITCODE -ne 0) { throw 'Testes falharam.' }
}
Write-Host 'Versão compilada: TaskbarMonitor.preview.exe'



