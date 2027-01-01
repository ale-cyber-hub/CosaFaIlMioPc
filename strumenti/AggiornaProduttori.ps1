# Rigenera dati\produttori.txt: prime sei cifre dell'indirizzo MAC -> produttore.
# Fonte: elenco pubblicato dal progetto Wireshark (GPL-2.0-or-later) per l'uso automatico.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$tmp = [IO.Path]::GetTempFileName()
try {
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -OutFile $tmp 'https://www.wireshark.org/download/automated/data/manuf'
    $righe = New-Object 'Collections.Generic.SortedDictionary[string,string]'
    foreach ($r in [IO.File]::ReadLines($tmp)) {
        $v = $r.Split("`t")
        if ($v.Count -lt 3 -or $v[0].Trim() -notmatch '^([0-9A-Fa-f]{2}):([0-9A-Fa-f]{2}):([0-9A-Fa-f]{2})$') { continue }
        $chiave = ($Matches[1] + $Matches[2] + $Matches[3]).ToUpperInvariant()
        $nome = ($v[2] -replace '(?i)[ ,]+(co\.?,? ?ltd\.?|inc\.?|corp(oration)?\.?|ltd\.?|llc\.?|gmbh|limited|s\.?p\.?a\.?|b\.?v\.?)\s*$', '' -replace '\s+', ' ').Trim(' ', ',')
        if ($nome.Length -gt 30) { $nome = $nome.Substring(0, 30).Trim() }
        $righe[$chiave] = "$chiave`t$nome"
    }
    if ($righe.Count -lt 20000) { throw "Elenco incompleto: $($righe.Count)" }
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\dati\produttori.txt')), [string[]]$righe.Values)
    "$($righe.Count) produttori"
} finally { Remove-Item $tmp }
