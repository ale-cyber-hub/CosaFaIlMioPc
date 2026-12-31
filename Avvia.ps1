# Uso: Avvia.ps1            chiede i permessi di amministratore
#      Avvia.ps1 -Limitata  parte senza permessi, con meno informazioni
param([switch]$Limitata)
$ErrorActionPreference = 'Stop'
try {
    $io = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $Limitata -and -not $io.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        try {
            Start-Process "$PSHOME\powershell.exe" -Verb RunAs -ArgumentList `
                "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`""
            return
        } catch { } # permesso rifiutato: si continua in modalita' limitata
    }
    . (Join-Path $PSScriptRoot 'Carica.ps1')
    [CosaFaIlMioPc.Applicazione]::Avvia($PSScriptRoot)
} catch {
    Add-Type -AssemblyName System.Windows.Forms
    [void][Windows.Forms.MessageBox]::Show("Avvio non riuscito:`r`n$_", 'Cosa sta facendo il mio PC?')
    exit 1
}
