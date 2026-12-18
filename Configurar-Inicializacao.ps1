param(
    [ValidateSet('Ativar','Desativar')][string]$Acao = 'Ativar',
    [switch]$Reiniciar,
    [switch]$ValidarSomente,
    [switch]$VerificarSensores,
    [switch]$Atualizar
)
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$sid = $identity.User.Value
$taskName = "TaskbarMonitor-$sid"
$exe = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'TaskbarMonitor.exe'))
$data = Join-Path $env:LOCALAPPDATA 'TaskbarMonitor'
$resultPath = Join-Path $data 'startup-result.json'
try {
    if (-not (Test-Path -LiteralPath $exe)) { throw 'Executavel do monitor nao encontrado junto deste script.' }
    $action = New-ScheduledTaskAction -Execute $exe -Argument '--startup' -WorkingDirectory $PSScriptRoot
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User $sid
    $trigger.Delay = 'PT8S'
    $principal = New-ScheduledTaskPrincipal -UserId $sid -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
    if ($ValidarSomente) {
        [pscustomobject]@{TaskName=$taskName;Executable=$action.Execute;Arguments=$action.Arguments;User=$trigger.UserId;Delay=$trigger.Delay;RunLevel=$principal.RunLevel;LogonType=$principal.LogonType;ExecutionTimeLimit=$settings.ExecutionTimeLimit} | ConvertTo-Json
        return
    }
    if (-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Autorize este procedimento uma vez como administrador.' }
    New-Item -ItemType Directory -Path $data -Force | Out-Null
    if ($Atualizar) {
        $newExe = Join-Path $PSScriptRoot 'TaskbarMonitor.preview.exe'
        if (-not (Test-Path -LiteralPath $newExe)) { throw 'Nova versao nao encontrada.' }
        foreach ($process in @(Get-CimInstance Win32_Process -Filter "Name='TaskbarMonitor.exe'")) {
            if ($process.ExecutablePath -and [IO.Path]::GetFullPath($process.ExecutablePath) -ieq $exe) {
                $running = Get-Process -Id $process.ProcessId -ErrorAction SilentlyContinue
                if ($running) { Stop-Process -Id $running.Id -Force; $running.WaitForExit(5000) | Out-Null }
            }
        }
        Copy-Item -LiteralPath $newExe -Destination $exe -Force
        if ((Get-FileHash $newExe).Hash -ne (Get-FileHash $exe).Hash) { throw 'Nova versao nao confere.' }
    }
    if ($Acao -eq 'Desativar') {
        $existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        if ($existing) { Disable-ScheduledTask -InputObject $existing | Out-Null }
    } else {
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'Monitor da Barra de Tarefas: sensores de CPU e placa-mae na sessao interativa do usuario, sem senha armazenada.' -Force | Out-Null
        $task = Get-ScheduledTask -TaskName $taskName
        if ($task.Principal.RunLevel -ne 'Highest' -or $task.Principal.LogonType -ne 'Interactive' -or $task.Actions[0].Execute -ne $exe) { throw 'A tarefa criada nao corresponde a configuracao solicitada.' }
        $prefPath = Join-Path $data 'settings.json'
        $prefs = if (Test-Path -LiteralPath $prefPath) { Get-Content -LiteralPath $prefPath -Raw | ConvertFrom-Json } else { [pscustomobject]@{indicators=@('cpu','ram','gpu','vram','session','weekly');autoRenew=$true;offset=8} }
        $prefs.indicators = @(@($prefs.indicators) + 'cpuTemp' + 'boardTemp' | Select-Object -Unique)
        $prefs | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $prefPath -Encoding UTF8
    }
    # Remove apenas o atalho legado deste monitor, depois de configurar a tarefa.
    $legacy = Join-Path ([Environment]::GetFolderPath('Startup')) 'Monitor CPU-Memoria.lnk'
    if (Test-Path -LiteralPath $legacy) { Remove-Item -LiteralPath $legacy -Force }
    if ($VerificarSensores -and $Acao -eq 'Ativar') {
        $diagnostic = Join-Path $data 'startup-sensors.txt'
        $check = Start-Process -FilePath $exe -ArgumentList ('--dump "' + $diagnostic + '"') -WorkingDirectory $PSScriptRoot -WindowStyle Hidden -PassThru
        if (-not $check.WaitForExit(25000) -or $check.ExitCode -ne 0) { throw 'A tarefa foi criada, mas a verificacao de sensores nao terminou corretamente.' }
    }
    if ($Reiniciar -and $Acao -eq 'Ativar') {
        foreach ($process in @(Get-CimInstance Win32_Process -Filter "Name='TaskbarMonitor.exe'")) {
            if ($process.ExecutablePath -and [IO.Path]::GetFullPath($process.ExecutablePath) -ieq $exe) {
                $running = Get-Process -Id $process.ProcessId -ErrorAction SilentlyContinue
                if ($running) { Stop-Process -Id $running.Id -Force; $running.WaitForExit(5000) | Out-Null }
            }
        }
        Start-ScheduledTask -TaskName $taskName
    }
    @{Success=$true;Action=$Acao;TaskName=$taskName;Executable=$exe;Updated=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding UTF8
} catch {
    New-Item -ItemType Directory -Path $data -Force | Out-Null
    @{Success=$false;Action=$Acao;Error=$_.Exception.Message;Updated=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding UTF8
    throw
}
