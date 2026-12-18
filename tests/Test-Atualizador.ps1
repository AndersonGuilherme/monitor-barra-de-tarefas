param(
 [Parameter(Mandatory=$true)][string]$BaselineZip,
 [Parameter(Mandatory=$true)][string]$NewPackage,
 [Parameter(Mandatory=$true)][string]$ExpectedVersion
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
$oldZip=[IO.Path]::GetFullPath($BaselineZip)
$testRoot=Join-Path ([IO.Path]::GetTempPath()) ('TaskbarMonitor-tests-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force|Out-Null
Expand-Archive -LiteralPath $oldZip -DestinationPath (Join-Path $testRoot 'old') -Force
$target=Join-Path $testRoot 'old\Monitor-Barra-de-Tarefas-v1.0.3-win-x64'
$newZip=[IO.Path]::GetFullPath($NewPackage)
$helper=Join-Path $PWD 'Aplicar-Atualizacao.ps1'
$before=(Get-FileHash (Join-Path $target 'TaskbarMonitor.exe')).Hash
$result=Join-Path $testRoot 'invalid-hash-result.json'
try { & $helper -PackagePath $newZip -InstallDirectory $target -ExpectedVersion $ExpectedVersion -ExpectedHash ('0'*64) -SemReiniciar -ResultPath $result; throw 'Aceitou hash incorreto' } catch { if($_.Exception.Message -eq 'Aceitou hash incorreto'){throw} }
if((Get-FileHash (Join-Path $target 'TaskbarMonitor.exe')).Hash -ne $before){throw 'Checksum incorreto alterou instalacao'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$badZip=Join-Path $testRoot 'malicious.zip'
$stream=[IO.File]::Create($badZip)
$archive=New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create)
$entry=$archive.CreateEntry(('Monitor-Barra-de-Tarefas-v'+$ExpectedVersion+'-win-x64/../../escape.txt'))
$writer=New-Object IO.StreamWriter($entry.Open());$writer.Write('should not escape');$writer.Dispose();$archive.Dispose();$stream.Dispose()
try { & $helper -PackagePath $badZip -InstallDirectory $target -ExpectedVersion $ExpectedVersion -ExpectedHash ((Get-FileHash $badZip).Hash) -SemReiniciar -ResultPath (Join-Path $testRoot 'bad-zip-result.json'); throw 'Aceitou ZIP malformado' } catch {if($_.Exception.Message -eq 'Aceitou ZIP malformado'){throw}}
if((Get-FileHash (Join-Path $target 'TaskbarMonitor.exe')).Hash -ne $before){throw 'ZIP malformado alterou instalacao'}
$sentinel=Join-Path $target 'settings.json'; [IO.File]::WriteAllText($sentinel,'preservar')
# Forca falha de escrita depois de pelo menos um arquivo substituido.
$locked=Join-Path $target 'TaskbarMonitor.exe.config'
$handle=[IO.File]::Open($locked,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
try {
 try { & $helper -PackagePath $newZip -InstallDirectory $target -ExpectedVersion $ExpectedVersion -ExpectedHash ((Get-FileHash $newZip).Hash) -SemReiniciar -ResultPath (Join-Path $testRoot 'rollback-result.json'); throw 'Escrita bloqueada nao falhou' } catch {if($_.Exception.Message -eq 'Escrita bloqueada nao falhou'){throw}}
} finally {$handle.Dispose()}
if((Get-FileHash (Join-Path $target 'TaskbarMonitor.exe')).Hash -ne $before){throw 'Rollback nao restaurou executavel'}
& $helper -PackagePath $newZip -InstallDirectory $target -ExpectedVersion $ExpectedVersion -ExpectedHash ((Get-FileHash $newZip).Hash) -SemReiniciar -ResultPath (Join-Path $testRoot 'success-result.json')
if((Get-Item (Join-Path $target 'TaskbarMonitor.exe')).VersionInfo.FileVersion -ne ($ExpectedVersion+'.0')){throw 'Versao final incorreta'}
if([IO.File]::ReadAllText($sentinel) -ne 'preservar'){throw 'Arquivo pessoal alterado'}
Write-Output 'OK: checksum invalido e ZIP malformado rejeitados; rollback com arquivo bloqueado; instalacao preservando dados locais.'

