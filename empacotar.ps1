param([string]$Version = '1.0.4')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use uma versão no formato 1.0.0.' }
& (Join-Path $PSScriptRoot 'compilar.ps1') -Testar
$dist = Join-Path $PSScriptRoot 'dist'
$package = Join-Path $dist ("Monitor-Barra-de-Tarefas-v$Version-win-x64")
New-Item -ItemType Directory -Path $package -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'TaskbarMonitor.preview.exe') -Destination (Join-Path $package 'TaskbarMonitor.exe') -Force
foreach ($file in @('TaskbarMonitor.exe.config','monitor.ico','Instalar.cmd','Instalar.ps1','Aplicar-Atualizacao.ps1','Configurar-Inicializacao.ps1','instalar-inicializacao.ps1','LEIA-ME.md','THIRD-PARTY-NOTICES.md')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination (Join-Path $package $file) -Force }
$lib = Join-Path $package 'LibreHardwareMonitor'
New-Item -ItemType Directory -Path $lib -Force | Out-Null
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'vendor\LibreHardwareMonitor') -File -Filter '*.dll' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $lib $_.Name) -Force }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses') -Destination $package -Recurse -Force
$zip = "$package.zip"
Compress-Archive -LiteralPath $package -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $([IO.Path]::GetFileName($zip))" | Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
Write-Host "Pacote: $zip"
