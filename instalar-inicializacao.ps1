$startup = [Environment]::GetFolderPath('Startup')
$s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $startup 'Monitor CPU-Memoria.lnk'))
$s.TargetPath = Join-Path $PSScriptRoot 'TaskbarMonitor.exe'
$s.Arguments = ''
$s.WorkingDirectory = $PSScriptRoot
$s.Save()
Write-Host 'Monitor configurado para iniciar com o Windows.'
