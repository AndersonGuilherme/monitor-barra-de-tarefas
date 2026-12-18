param(
    [Parameter(Mandatory=$true)][string]$PackagePath,
    [Parameter(Mandatory=$true)][string]$InstallDirectory,
    [Parameter(Mandatory=$true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$ExpectedVersion,
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedHash,
    [int]$MainPid = 0,
    [switch]$SemReiniciar,
    [string]$ResultPath = (Join-Path $env:LOCALAPPDATA 'TaskbarMonitor\update-result.json')
)
$ErrorActionPreference = 'Stop'
$target = [IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$exe = Join-Path $target 'TaskbarMonitor.exe'
$zip = [IO.Path]::GetFullPath($PackagePath)
$work = Join-Path ([IO.Path]::GetDirectoryName($zip)) ('apply-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'stage'
$backup = Join-Path $work 'backup'
$root = "Monitor-Barra-de-Tarefas-v$ExpectedVersion-win-x64"
$allowedRoot = @('TaskbarMonitor.exe','TaskbarMonitor.exe.config','monitor.ico','Instalar.cmd','Instalar.ps1','Configurar-Inicializacao.ps1','instalar-inicializacao.ps1','Aplicar-Atualizacao.ps1','LEIA-ME.md','THIRD-PARTY-NOTICES.md')
$files = New-Object 'System.Collections.Generic.List[string]'
$copied = New-Object 'System.Collections.Generic.List[string]'
$changed = $false
$stopped = $false
function Write-Result([bool]$success, [string]$message) {
    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($ResultPath))) -Force | Out-Null
    @{Success=$success;Version=$ExpectedVersion;Message=$message;Backup=$backup;Updated=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
}
try {
    if (-not (Test-Path -LiteralPath $exe) -or $target -eq [IO.Path]::GetPathRoot($target).TrimEnd('\')) { throw 'Pasta de instalacao invalida.' }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ine $ExpectedHash) { throw 'Checksum incorreto. Nenhum arquivo da instalacao foi alterado.' }
    New-Item -ItemType Directory -Path $stage,$backup -Force | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        $expanded = 0L
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName.Replace('\','/')
            if ($name -match '(^|/)\.\.?(/|$)|:|^/' -or -not $name.StartsWith($root + '/', [StringComparison]::Ordinal)) { throw 'Estrutura de ZIP nao permitida.' }
            if (-not $entry.Name) { continue }
            $relative = $name.Substring($root.Length + 1)
            $allowed = $allowedRoot -contains $relative
            if ($relative -match '^LibreHardwareMonitor/[a-zA-Z0-9_.-]+\.dll$' -or $relative -match '^licenses/[a-zA-Z0-9_.-]+\.(txt|md)$') { $allowed = $true }
            if (-not $allowed -or -not $seen.Add($relative)) { throw ('Arquivo inesperado ou duplicado no ZIP: ' + $relative) }
            $expanded += $entry.Length
            if ($expanded -gt 250MB -or $entry.Length -gt 100MB) { throw 'Pacote maior que o limite permitido.' }
            $destination = [IO.Path]::GetFullPath((Join-Path $stage $relative))
            if (-not $destination.StartsWith($stage + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Arquivo fora da pasta temporaria.' }
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($destination)) -Force | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $destination, $false)
            $files.Add($relative)
        }
    } finally { $archive.Dispose() }
    foreach ($required in @('TaskbarMonitor.exe','TaskbarMonitor.exe.config','monitor.ico','Aplicar-Atualizacao.ps1','Configurar-Inicializacao.ps1','LibreHardwareMonitor/LibreHardwareMonitorLib.dll')) {
        if (-not $files.Contains($required)) { throw ('Pacote incompleto: ' + $required) }
    }
    $newVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $stage 'TaskbarMonitor.exe')).FileVersion
    if ([version]$newVersion -ne [version]($ExpectedVersion + '.0')) { throw 'Versao do executavel diferente da publicacao.' }
    foreach ($relative in $files) {
        $old = Join-Path $target $relative
        if (Test-Path -LiteralPath $old) {
            if (Test-Path -LiteralPath $old -PathType Container) { throw 'A instalacao contem uma pasta no lugar de um arquivo esperado.' }
            $save = Join-Path $backup $relative
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($save)) -Force | Out-Null
            Copy-Item -LiteralPath $old -Destination $save -Force
        }
    }
    if ($MainPid -gt 0) {
        $process = Get-CimInstance Win32_Process -Filter "ProcessId=$MainPid" -ErrorAction SilentlyContinue
        if ($process -and $process.ExecutablePath -and [IO.Path]::GetFullPath($process.ExecutablePath) -ieq $exe) {
            $running = Get-Process -Id $MainPid -ErrorAction SilentlyContinue
            if ($running) { Stop-Process -Id $running.Id -Force; $running.WaitForExit(8000) | Out-Null; $stopped = $true }
        } elseif ($process) { throw 'O processo indicado nao pertence a esta instalacao.' }
    }
    foreach ($relative in $files) {
        $destination = Join-Path $target $relative
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($destination)) -Force | Out-Null
        $copied.Add($relative); $changed = $true
        Copy-Item -LiteralPath (Join-Path $stage $relative) -Destination $destination -Force
    }
    foreach ($relative in $files) {
        if ((Get-FileHash -LiteralPath (Join-Path $target $relative)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $stage $relative)).Hash) { throw ('Arquivo instalado nao confere: ' + $relative) }
    }
    # Nao altera preferencias, login, atalhos nem a tarefa agendada existente.
    Write-Result $true 'Atualizacao instalada. Preferencias e inicializacao preservadas.'
    if (-not $SemReiniciar) {
        $new = Start-Process -FilePath $exe -ArgumentList '--settings' -WorkingDirectory $target -WindowStyle Hidden -PassThru
        Start-Sleep -Seconds 3
        $new.Refresh()
        if ($new.HasExited -and $new.ExitCode -ne 0) { throw 'A nova versao nao iniciou corretamente.' }
    }
} catch {
    $message = $_.Exception.Message
    if ($changed) {
        foreach ($relative in $copied) {
            $old = Join-Path $backup $relative
            $destination = Join-Path $target $relative
            if (Test-Path -LiteralPath $old) {
                $identical = (Test-Path -LiteralPath $destination -PathType Leaf) -and ((Get-FileHash -LiteralPath $old).Hash -eq (Get-FileHash -LiteralPath $destination).Hash)
                if (-not $identical) { Copy-Item -LiteralPath $old -Destination $destination -Force }
            }
            elseif (Test-Path -LiteralPath $destination) { Remove-Item -LiteralPath $destination -Force }
        }
    }
    Write-Result $false ($message + $(if ($changed) { ' Versao anterior restaurada.' } else { ' Instalacao preservada.' }))
    if ($stopped -and -not $SemReiniciar) { Start-Process -FilePath $exe -ArgumentList '--settings' -WorkingDirectory $target -WindowStyle Hidden }
    throw
}
