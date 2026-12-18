$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$cache = Join-Path $PSScriptRoot '.cache'
$vendor = Join-Path $PSScriptRoot 'vendor\LibreHardwareMonitor'
New-Item -ItemType Directory -Path $cache,$vendor -Force | Out-Null
$zip = Join-Path $cache 'LibreHardwareMonitor-v0.9.6.zip'
$hash = '086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001'
if (-not (Test-Path -LiteralPath $zip)) {
    Invoke-WebRequest -UseBasicParsing 'https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip' -OutFile $zip
}
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { throw 'Arquivo da biblioteca inválido: o SHA256 não corresponde à versão oficial.' }
Expand-Archive -LiteralPath $zip -DestinationPath $vendor -Force
Write-Host 'Dependência oficial LibreHardwareMonitor v0.9.6 verificada.'
