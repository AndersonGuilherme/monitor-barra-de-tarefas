$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Configurar-Inicializacao.ps1'
$hostExe = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
Start-Process -FilePath $hostExe -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "' + $script + '" -Acao Ativar -Reiniciar') -WorkingDirectory $PSScriptRoot -Verb RunAs -WindowStyle Hidden
Write-Host 'Autorize a configuracao uma vez na confirmacao do Windows.'
