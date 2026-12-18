# Abre a versão executável do monitor, sem recompilar o código a cada login.
Start-Process -FilePath (Join-Path $PSScriptRoot 'TaskbarMonitor.exe') -WorkingDirectory $PSScriptRoot -WindowStyle Hidden
