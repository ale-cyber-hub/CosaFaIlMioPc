# Avvia davvero l'exe portatile, aspetta la finestra, la chiude e controlla che la cronologia sia stata scritta.
# Come amministratore (per esempio su GitHub) prova anche la raccolta completa.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot '..\dist\CosaFaIlMioPc.exe'
$dati = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CosaFaIlMioPc'
$presente = Test-Path $dati
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$p = Start-Process $exe -ArgumentList '--limited' -PassThru
$aperta = $false
foreach ($i in 1..40) {
    Start-Sleep -Milliseconds 500; $p.Refresh()
    if ($p.HasExited) { break }
    if ($p.MainWindowTitle -match '^(Cosa sta facendo|What is my PC)') { $aperta = $true; break }
}
if (-not $aperta) { if (-not $p.HasExited) { Stop-Process -Id $p.Id }; throw 'La finestra non si e'' aperta' }
"finestra: $($p.MainWindowTitle)"
1..3 | ForEach-Object { Start-Sleep 1; curl.exe -s -o NUL https://example.com/ }
Start-Sleep 4
[void]$p.CloseMainWindow()
if (-not $p.WaitForExit(10000)) { Stop-Process -Id $p.Id; throw 'La finestra non si e'' chiusa' }
if ($p.ExitCode) { throw "Codice di uscita $($p.ExitCode)" }
$righe = @(Get-Content (Join-Path $dati 'cronologia.tsv') -Encoding UTF8 | Where-Object { $_ -like "G`t*" })
"cronologia: $($righe.Count) righe; amministratore: $admin"
if ($admin) {
    $curl = @($righe | Where-Object { $_ -match 'curl\.exe\texample\.com\t' -and [long]$_.Split("`t")[9] -gt 0 })
    if (-not $curl) { throw 'Il traffico di prova verso example.com non e'' stato misurato' }
    'traffico di prova misurato'
}
if (-not (Test-Path (Join-Path $dati 'avvii.tsv'))) { throw 'L''elenco degli avvii automatici non e'' stato letto' }
if (-not $presente) { 'cronologia.tsv', 'avvii.tsv' | ForEach-Object { Remove-Item (Join-Path $dati $_) }; Remove-Item $dati }
'Exe provato'
