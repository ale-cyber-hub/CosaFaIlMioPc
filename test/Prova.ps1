# Prove della logica, senza permessi speciali.
. (Join-Path $PSScriptRoot '..\Carica.ps1')
$script:errori = 0
[CosaFaIlMioPc.Lingua]::Inglese = $false
function Assert-Equal($nome, $atteso, $avuto) {
    if ("$atteso" -ceq "$avuto") { "ok      $nome" } else { $script:errori++; "ERRORE  $nome - atteso '$atteso', avuto '$avuto'" }
}
$ip = { param($s) [Net.IPAddress]::Parse($s) }
$locali = New-Object 'Collections.Generic.HashSet[Net.IPAddress]'
[void]$locali.Add((& $ip '192.168.1.5')); [void]$locali.Add((& $ip '127.0.0.1')); [void]$locali.Add((& $ip '2001:db8::5'))
function New-Payload($procId, $size, $d, $s, $dp, $sp) {
    [byte[]]([BitConverter]::GetBytes([int]$procId) + [BitConverter]::GetBytes([int]$size) + (& $ip $d).GetAddressBytes() + (& $ip $s).GetAddressBytes() +
        @(($dp -shr 8), ($dp -band 255), ($sp -shr 8), ($sp -band 255)) + (,0 * 8))
}
$L = [CosaFaIlMioPc.Lettore]
$e = $L::LeggiRete(10, (New-Payload 77 1500 '93.184.216.34' '192.168.1.5' 443 50000), $locali)
Assert-Equal 'IPv4 inviati' '77 Inviati 93.184.216.34 443 50000 1500' "$($e.Pid) $($e.Tipo) $($e.Remoto) $($e.PortaRemota) $($e.PortaLocale) $($e.Byte)"
$e = $L::LeggiRete(43, (New-Payload 77 900 '192.168.1.5' '93.184.216.34' 50000 443), $locali)
Assert-Equal 'indirizzi scambiati' 'Ricevuti 93.184.216.34 443 50000' "$($e.Tipo) $($e.Remoto) $($e.PortaRemota) $($e.PortaLocale)"
$e = $L::LeggiRete(27, (New-Payload 8 10 '2001:db8:1::9' '2001:db8::5' 443 5), $locali)
Assert-Equal 'IPv6 ricevuti' 'Ricevuti 2001:db8:1::9' "$($e.Tipo) $($e.Remoto)"
Assert-Equal 'traffico interno ignorato' '' $L::LeggiRete(10, (New-Payload 1 1 '127.0.0.1' '127.0.0.1' 1 2), $locali)
Assert-Equal 'dati troncati ignorati' '' $L::LeggiRete(10, [byte[]](1,2,3), $locali)

$u = [Text.Encoding]::Unicode
$dns = [byte[]]($u.GetBytes("WWW.Spotify.com`0") + (,0 * 16) + $u.GetBytes("type:  5 cdn.spotify.com;::ffff:35.1.2.3;2001:db8::77;`0"))
$x = $L::LeggiDns($dns)
Assert-Equal 'DNS' 'www.spotify.com 35.1.2.3 2001:db8::77' "$($x.Nome) $($x.Indirizzi -join ' ')"

$sid = [byte[]](1,1,0,0,0,0,0,16,0,32,0,0)
$avvio = [byte[]]([BitConverter]::GetBytes([int]4321) + (,0 * 44) + $sid + $u.GetBytes("\Device\X\a.exe`0"))
$n = 0; $f = $L::LeggiAvvio(4, $avvio, [ref]$n)
Assert-Equal 'avvio processo' '4321 \Device\X\a.exe' "$n $f"

$int = New-Object CosaFaIlMioPc.Intervalli
$int.Aggiungi('35.0.0.0/8', 'Grande'); $int.Aggiungi('35.1.0.0/16', 'Piccolo'); $int.Aggiungi('2001:db8::/33', 'Sei')
Assert-Equal 'intervallo piu preciso' 'Piccolo Grande Sei' "$($int.Trova((& $ip '35.1.9.9'))) $($int.Trova((& $ip '35.2.0.1'))) $($int.Trova((& $ip '2001:db8::1')))"
Assert-Equal 'fuori intervallo' '' "$($int.Trova((& $ip '36.0.0.1')))$($int.Trova((& $ip '2001:db8:8000::1')))"
$veri = [CosaFaIlMioPc.Intervalli]::Leggi((Join-Path $PSScriptRoot '..\dati\intervalli.txt'))
Assert-Equal 'elenco reale' 'Cloudflare (ospita servizi di altri)' $veri.Trova((& $ip '104.18.42.230'))

$trova = [Func[int, CosaFaIlMioPc.Identita]] { param($p) $i = New-Object CosaFaIlMioPc.Identita; $i.Chiave = "p$p"; $i.Nome = "Prog$p"; $i.File = "prog$p.exe"; $i }
$r = New-Object CosaFaIlMioPc.Registro $trova, $int
$t = [datetime]'2026-01-01 10:00'
function New-Evento($tipo, $porta, $byte) {
    $v = New-Object CosaFaIlMioPc.EventoRete; $v.Pid = 1; $v.Tipo = $tipo; $v.Remoto = & $ip '35.1.2.3'; $v.PortaRemota = 443; $v.PortaLocale = $porta; $v.Byte = $byte; $v
}
$r.Dns(1, $x)
0..7 | ForEach-Object { $r.Rete((New-Evento 'Connessione' (100 + $_) 0), $t.AddSeconds(60 * $_), $false, $false) }
$r.Rete((New-Evento 'Inviati' 100 (60MB)), $t.AddMinutes(8), $true, $false)
$r.Rete((New-Evento 'Connessione' 100 0), $t.AddMinutes(8), $false, $true)
$p = $r.Copia()[0]
Assert-Equal 'conteggio senza doppioni' '8 62914560' "$($p.Connessioni) $($p.Inviati)"
Assert-Equal 'nome e azienda' 'www.spotify.com Spotify' "$($p.Destinazioni[0].Nome) $($p.Destinazioni[0].Gestore)"
Assert-Equal 'intervallo regolare' 60 ([CosaFaIlMioPc.Spiegazioni]::Regolarita($p.Destinazioni[0].Orari))
Assert-Equal 'tre osservazioni' 3 ([CosaFaIlMioPc.Spiegazioni]::Osservazioni($p).Count)
$frase = [CosaFaIlMioPc.Spiegazioni]::Descrivi($p, $t, $t.AddMinutes(9), $true, [NullString]::Value)
Assert-Equal 'frase' $true ($frase.StartsWith("Prog1 ha usato 8 collegamenti da quando hai aperto questa finestra verso Spotify. In tutto ha inviato 60,0 MB e ricevuto 0 byte."))
[CosaFaIlMioPc.Lingua]::Inglese = $true
$frase = [CosaFaIlMioPc.Spiegazioni]::Descrivi($p, $t, $t.AddMinutes(9), $true, 'today')
Assert-Equal 'frase in inglese' $true ($frase.StartsWith('Prog1 used 8 connections today to Spotify. In total it sent 60.0 MB and received 0 bytes.'))
Assert-Equal 'nessuna parola italiana' $false ($frase -match 'Da notare|inviato|collega|circa')
Assert-Equal 'azienda in inglese' 'Fastly (hosts other services)' ([CosaFaIlMioPc.Lingua]::Mostra('Fastly (ospita servizi di altri)'))
[CosaFaIlMioPc.Lingua]::Inglese = $false
Assert-Equal 'dominio simile non confuso' '' ([CosaFaIlMioPc.Spiegazioni]::Gestore('notgoogle.com'))
Assert-Equal 'rete locale' 'True False' "$([CosaFaIlMioPc.Registro]::ReteLocale((& $ip '172.20.1.1'))) $([CosaFaIlMioPc.Registro]::ReteLocale((& $ip '172.40.1.1')))"
Assert-Equal 'chiave stabile' $true ([CosaFaIlMioPc.Processi]::ChiaveStabile('C:\A_1.2.3\x.exe') -ceq [CosaFaIlMioPc.Processi]::ChiaveStabile('C:\A_1.10.0\x.exe'))

# Cronologia, in una cartella temporanea
$cartella = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
try {
    $s = New-Object CosaFaIlMioPc.Storico $cartella, $t
    Assert-Equal 'primo giorno: nessun avviso' 0 $r.Versa($s, $t).Count
    [void]$r.Versa($s, $t)
    Assert-Equal 'nessun doppio conteggio' '8 62914560' "$($s.Periodo($t, 1)[0].Connessioni) $($s.Periodo($t, 1)[0].Inviati)"
    $domani = $t.AddDays(1).AddHours(1)
    $v = New-Evento 'Connessione' 900 0; $v.Pid = 2
    $r.Rete($v, $domani, $false, $false)
    $r.Rete((New-Evento 'Inviati' 100 5), $domani, $false, $false)
    Assert-Equal 'avviso solo per il programma nuovo' 'Prog2' "$($r.Versa($s, $domani) | ForEach-Object Nome)"
    $s.Salva()
    [IO.File]::AppendAllText($s.File, "G`trovinata`r`n")
    $s2 = New-Object CosaFaIlMioPc.Storico $cartella, $domani
    $sette = $s2.Periodo($domani, 7) | Where-Object { $_.Id.Nome -eq 'Prog1' }
    Assert-Equal 'rilettura' '8 62914565 www.spotify.com' "$($sette.Connessioni) $($sette.Inviati) $($sette.Destinazioni[0].Nome)"
    Assert-Equal 'solo oggi' '5' ($s2.Periodo($domani, 1) | Where-Object { $_.Id.Nome -eq 'Prog1' }).Inviati
    Assert-Equal 'nomi ricordati' 'www.spotify.com' $s2.NomiRicordati()[0].Nome
    $s3 = New-Object CosaFaIlMioPc.Storico $cartella, $t.AddDays(40)
    Assert-Equal 'dati vecchi eliminati' '0 0' "$($s3.Periodo($t.AddDays(40), 60).Count) $($s3.NomiRicordati().Count)"
    $s2.Cancella($domani)
    Assert-Equal 'cancellazione' 'False 0' "$(Test-Path -LiteralPath $s2.File) $($s2.Periodo($domani, 30).Count)"
} finally { if (Test-Path -LiteralPath $cartella) { Remove-Item -LiteralPath $cartella -Recurse } }
"tabella TCP reale: $([CosaFaIlMioPc.TabellaTcp]::Leggi().Count) connessioni"
if ($script:errori) { "$($script:errori) prove fallite"; exit 1 } else { 'Tutte le prove superate' }
