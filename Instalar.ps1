param(
    [string]$Destino = (Join-Path $env:LOCALAPPDATA 'Programs\TaskbarMonitor'),
    [switch]$SemInicializacao,
    [switch]$SemAbrir,
    [switch]$SomenteArquivos
)
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitOperatingSystem) { throw 'Este pacote requer Windows de 64 bits.' }
$source = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$target = [IO.Path]::GetFullPath($Destino).TrimEnd('\')
if ($source -eq $target) { throw 'Extraia o ZIP em outra pasta antes de instalar neste destino.' }
$required = @('TaskbarMonitor.exe','TaskbarMonitor.exe.config','monitor.ico','Aplicar-Atualizacao.ps1','Configurar-Inicializacao.ps1','instalar-inicializacao.ps1','LEIA-ME.md','THIRD-PARTY-NOTICES.md')
foreach ($file in $required) { if (-not (Test-Path -LiteralPath (Join-Path $source $file))) { throw "Arquivo ausente: $file. Extraia o ZIP completo antes de instalar." } }
if (-not (Test-Path -LiteralPath (Join-Path $source 'LibreHardwareMonitor\LibreHardwareMonitorLib.dll'))) { throw 'A pasta de bibliotecas não foi extraída.' }
if (-not $SomenteArquivos -and @(Get-Process TaskbarMonitor -ErrorAction SilentlyContinue).Count -gt 0) { throw 'Encerre o monitor pelo menu Sair, perto do relógio, antes de instalar ou atualizar.' }
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach ($file in $required) { Copy-Item -LiteralPath (Join-Path $source $file) -Destination (Join-Path $target $file) -Force }
$deps = Join-Path $target 'LibreHardwareMonitor'
New-Item -ItemType Directory -Path $deps -Force | Out-Null
Get-ChildItem -LiteralPath (Join-Path $source 'LibreHardwareMonitor') -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $deps $_.Name) -Force }
$licenses = Join-Path $source 'licenses'
if (Test-Path -LiteralPath $licenses) { Copy-Item -LiteralPath $licenses -Destination $target -Recurse -Force }
if (-not $SomenteArquivos) {
    $shell = New-Object -ComObject WScript.Shell
    foreach ($folder in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))) {
        $shortcut = $shell.CreateShortcut((Join-Path $folder 'Monitor da Barra de Tarefas.lnk'))
        $shortcut.TargetPath = Join-Path $target 'TaskbarMonitor.exe'
        $shortcut.Arguments = '--settings'
        $shortcut.WorkingDirectory = $target
        $shortcut.IconLocation = Join-Path $target 'monitor.ico'
        $shortcut.Save()
    }
    if (-not $SemInicializacao) {
        $hostExe = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $configure = Join-Path $target 'Configurar-Inicializacao.ps1'
        $run = Start-Process -FilePath $hostExe -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "' + $configure + '" -Acao Ativar' + $(if (-not $SemAbrir) { ' -Reiniciar' } else { '' })) -WorkingDirectory $target -Verb RunAs -WindowStyle Hidden -PassThru
        $run.WaitForExit()
        if ($run.ExitCode -ne 0) { throw 'Os arquivos foram instalados, mas a inicializacao com temperaturas nao foi autorizada. Ative-a na aba Temperaturas.' }
    }
}
Write-Host "Monitor instalado em: $target"
Write-Host 'Conecte sua conta na aba Conta Claude. Para CPU e placa-mãe, consulte a aba Temperaturas e as instruções do PawnIO no LEIA-ME.'
if (-not $SemAbrir -and ($SemInicializacao -or $SomenteArquivos)) { Start-Process -FilePath (Join-Path $target 'TaskbarMonitor.exe') -ArgumentList '--settings' -WorkingDirectory $target -WindowStyle Hidden }
