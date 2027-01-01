# Prove delle schede aggiuntive, senza rete e senza permessi speciali.
. (Join-Path $PSScriptRoot '..\Carica.ps1')
Add-Type -AssemblyName System.IO.Compression
[CosaFaIlMioPc.Lingua]::Inglese = $false
$script:errori = 0
function Assert-Equal($nome, $atteso, $avuto) {
    if ("$atteso" -ceq "$avuto") { "ok      $nome" } else { $script:errori++; "ERRORE  $nome - atteso '$atteso', avuto '$avuto'" }
}
function Assert-Errore($nome, [scriptblock]$b) { $e = $false; try { [void](& $b) } catch { $e = $true }; Assert-Equal $nome $true $e }
$ascii = [Text.Encoding]::ASCII; $ora = [datetime]'2027-01-01 10:00'
$cartella = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid()); [void](New-Item -ItemType Directory $cartella)
try {
    # Rete
    $S = [CosaFaIlMioPc.ScansioneLan]
    $i = $S::Indirizzi('192.168.1.77', 24); Assert-Equal 'indirizzi /24' '254 192.168.1.1 192.168.1.254' "$($i.Count) $($i[0]) $($i[253])"
    $i = $S::Indirizzi('10.1.2.3', 8); Assert-Equal 'rete grande limitata' '254 10.1.2.1' "$($i.Count) $($i[0])"
    Assert-Equal 'rete piccola' 6 $S::Indirizzi('192.168.1.10', 29).Count
    $nb = [byte[]]((,0 * 56) + 2 + $ascii.GetBytes('GRUPPO         ') + 0 + 0x84 + 0 + $ascii.GetBytes('PC-SALA        ') + 0 + 4 + 0)
    Assert-Equal 'nome NetBIOS' 'PC-SALA' $S::LeggiNetbios($nb)
    $ptr = [byte[]](0,0,0x85,0x80,0,1,0,1,0,0,0,0, 1,49,0,0,12,0,1, 0xC0,12,0,12,0,1,0,0,0,9,0,9, 3,110,97,115,3,108,97,110,0)
    Assert-Equal 'nome dal router' 'nas' $S::LeggiPtr($ptr)
    Assert-Equal 'risposta in cerchio' '' $S::LeggiPtr([byte[]](0,0,0x85,0x80,0,1,0,1,0,0,0,0,0xC0,12,0,12,0,1))
    $p = New-Object CosaFaIlMioPc.Produttori ([CosaFaIlMioPc.Dati]::Apri((Join-Path $PSScriptRoot '..'), 'produttori.txt'))
    Assert-Equal 'produttore' $true ($p.Trova('00:00:0C:11:22:33') -like 'Cisco*'); Assert-Equal 'indirizzo casuale' '*' $p.Trova('FA:12:34:00:00:01')
    function New-Disp($mac, $ip) { $d = New-Object CosaFaIlMioPc.Dispositivo; $d.Mac = $mac; $d.Indirizzo = $ip; $d }
    function New-Elenco { $l = New-Object 'Collections.Generic.List[CosaFaIlMioPc.Dispositivo]'; foreach ($d in $args) { $l.Add($d) }; , $l }
    $a = New-Object CosaFaIlMioPc.ArchivioDispositivi $cartella
    Assert-Equal 'prima ricerca senza avvisi' 0 $a.Unisci('R1', (New-Elenco (New-Disp 'A' '192.168.1.2')), $ora).Count
    $a.Elenco('R1')[0].NomeScelto = 'Tablet'; $a.Salva()
    $a = New-Object CosaFaIlMioPc.ArchivioDispositivi $cartella
    Assert-Equal 'dispositivo nuovo' 'B' "$($a.Unisci('R1', (New-Elenco (New-Disp 'B' '192.168.1.3')), $ora) | % Mac)"
    Assert-Equal 'assente ma ricordato' 'B:True A:False:Tablet' "$(($a.Elenco('R1') | % { if ($_.Mac -eq 'A') { "A:$($_.Presente):$($_.NomeScelto)" } else { "$($_.Mac):$($_.Presente)" } }) -join ' ')"
    Assert-Equal 'altra rete separata' 0 $a.Unisci('R2', (New-Elenco (New-Disp 'C' '10.0.0.2')), $ora).Count

    # Porte: un servizio vero aperto qui
    $t = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback, 0); $t.Start(); $n = $t.LocalEndpoint.Port
    $id = [Func[int, CosaFaIlMioPc.Identita]] { param($x) $o = New-Object CosaFaIlMioPc.Identita; $o.Nome = "$x"; $o }
    $q = [CosaFaIlMioPc.Porte]::QuestoPc($id) | ? { $_.Numero -eq $n }; Assert-Equal 'porta di questo PC' "$PID True" "$($q.Programma) $($q.SoloQuestoPc)"; $t.Stop()
    Assert-Errore 'porte su internet rifiutate' { [CosaFaIlMioPc.Porte]::Controlla('8.8.8.8') }
    Assert-Equal 'solo rete locale' 'True True False False' "$(('192.168.0.1', '172.31.0.1', '172.32.0.1', '127.0.0.1' | % { [CosaFaIlMioPc.Porte]::Consentito($_) }))"

    # Link
    $K = [CosaFaIlMioPc.Link]
    Assert-Equal 'link con @' 'evil.example' $K::Leggi('https://banca.it@evil.example/x').DnsSafeHost
    Assert-Equal 'indizi @' 1 $K::Indizi($K::Leggi('https://banca.it@evil.example/x')).Count
    Assert-Equal 'link pulito' 0 $K::Indizi($K::Leggi('example.com/a')).Count
    Assert-Equal 'numero, http e porta' 3 $K::Indizi($K::Leggi('http://203.0.113.5:8081/')).Count
    Assert-Equal 'lettere che imitano' 1 $K::Indizi($K::Leggi("https://p$([char]0x430)ypal.com/")).Count
    Assert-Errore 'schema rifiutato' { $K::Leggi('file://c/windows') }
    $nota = ''; $r = $K::Segui('http://127.0.0.1:9/', [ref]$nota); Assert-Equal 'rete locale non contattata' '1 0 True' "$($r.Count) $($r[0].Codice) $($nota.Length -gt 0)"

    # File
    $F = [CosaFaIlMioPc.ControlloFile]
    $f1 = Join-Path $cartella 'fattura.pdf'; [IO.File]::WriteAllBytes($f1, $ascii.GetBytes('MZ finto programma'))
    $e = $F::Esamina($f1); Assert-Equal 'programma travestito' '1 1' "$($e.Avvisi.Count) $($e.Firma)"
    Assert-Equal 'hash del file' (Get-FileHash $f1).Hash.ToLower() $e.Sha256
    $av = New-Object 'Collections.Generic.List[string]'; $F::Nome('foto.jpg.exe', 'exe', $av); Assert-Equal 'doppia estensione' 1 $av.Count
    $firmato = Get-ChildItem "$env:ProgramFiles\dotnet\dotnet.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    $e = $F::Esamina($firmato.FullName); Assert-Equal 'firma vera' '0 True' "$($e.Firma) $($e.Firmatario.Length -gt 0)"
    $b = [IO.File]::ReadAllBytes($firmato.FullName); $b[2000] = $b[2000] -bxor 1; $f2 = Join-Path $cartella 'alterato.exe'; [IO.File]::WriteAllBytes($f2, $b)
    Assert-Equal 'file alterato' 2 $F::Esamina($f2).Firma

    # Password
    $P = [CosaFaIlMioPc.PasswordViolate]
    Assert-Equal 'impronta' '5BAA61E4C9B93F3F0682250B6CF8331B7EE68FD8' $P::Impronta('password')
    Assert-Equal 'conteggio' '42 0' "$($P::Conta("0000:1`r`n1E4C9B93F3F0682250B6CF8331B7EE68FD8:42", $P::Impronta('password'))) $($P::Conta('1E4C9B93F3F0682250B6CF8331B7EE68FD8:0', $P::Impronta('password')))"

    # Metadati: JPEG vero con EXIF (verso 6, modello, GPS), commento e dati in coda
    $bmp = New-Object Drawing.Bitmap 40, 20; 0..39 | % { $x = $_; 0..19 | % { $bmp.SetPixel($x, $_, [Drawing.Color]::FromArgb($x * 6, $_ * 12, 90)) } }
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Jpeg); $jpg = $ms.ToArray()
    function U2($v) { [byte[]](($v -shr 8), ($v -band 255)) }; function U4($v) { (U2 ($v -shr 16)) + (U2 ($v -band 65535)) }
    function Voce($c, $t, $q, $v) { (U2 $c) + (U2 $t) + (U4 $q) + $v }
    $tiff = $ascii.GetBytes('MM') + (U2 42) + (U4 8) + (U2 3) + (Voce 0x110 2 8 (U4 50)) + (Voce 0x112 3 1 ((U2 6) + (U2 0))) + (Voce 0x8825 4 1 (U4 58)) + (U4 0) + $ascii.GetBytes("Phone X`0") +
        (U2 4) + (Voce 1 2 2 $ascii.GetBytes("N`0`0`0")) + (Voce 2 5 3 (U4 112)) + (Voce 3 2 2 $ascii.GetBytes("W`0`0`0")) + (Voce 4 5 3 (U4 136)) + (U4 0) +
        (U4 41) + (U4 1) + (U4 30) + (U4 1) + (U4 0) + (U4 1) + (U4 12) + (U4 1) + (U4 15) + (U4 1) + (U4 0) + (U4 1)
    $corpo = $ascii.GetBytes("Exif`0`0") + $tiff
    $finto = [byte[]]($jpg[0..1] + 0xFF + 0xE1 + (U2 ($corpo.Count + 2)) + $corpo + 0xFF + 0xFE + (U2 9) + $ascii.GetBytes('segreto') + $jpg[2..($jpg.Count - 1)] + $ascii.GetBytes('VIDEO'))
    $foto = Join-Path $cartella 'foto.jpg'; [IO.File]::WriteAllBytes($foto, $finto); $prima = (Get-FileHash $foto).Hash
    $M = [CosaFaIlMioPc.Metadati]; $l = $M::Leggi($foto)
    Assert-Equal 'posizione letta' $true ($l -contains 'POSIZIONE dello scatto: 41.5000, -12.2500'); Assert-Equal 'dati trovati' 4 $l.Count
    $pulita = $M::Pulisci($foto); $c = [IO.File]::ReadAllBytes($pulita); $testo = $ascii.GetString($c)
    Assert-Equal 'foto pulita' '0 False' "$($M::Leggi($pulita).Count) $($testo -match 'Phone|segreto|VIDEO')"
    Assert-Equal 'originale intatto' $prima (Get-FileHash $foto).Hash
    $x1 = New-Object Drawing.Bitmap $foto; $x2 = New-Object Drawing.Bitmap $pulita
    $diversi = 0; 0..39 | % { $x = $_; 0..19 | % { if ($x1.GetPixel($x, $_) -ne $x2.GetPixel($x, $_)) { $diversi++ } } }
    Assert-Equal 'immagine identica, verso conservato' '0 6' "$diversi $($x2.GetPropertyItem(0x112).Value[0] + $x2.GetPropertyItem(0x112).Value[1])"; $x1.Dispose(); $x2.Dispose()
    Assert-Equal 'seconda copia' $true ($M::Pulisci($foto) -like '*(pulito 2).jpg')
    [IO.File]::WriteAllBytes("$cartella\rotta.jpg", $finto[0..200]); Assert-Errore 'foto incompleta rifiutata' { $M::Pulisci("$cartella\rotta.jpg") }
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray()
    [IO.File]::WriteAllBytes("$cartella\a.png", [byte[]]($png[0..32] + (U4 9) + $ascii.GetBytes("tEXtAutore`0Io") + (U4 0) + $png[33..($png.Count - 1)]))
    $y = $M::Pulisci("$cartella\a.png"); $z = New-Object Drawing.Bitmap $y; Assert-Equal 'PNG pulito' '1 0 40' "$($M::Leggi("$cartella\a.png").Count) $($M::Leggi($y).Count) $($z.Width)"; $z.Dispose()
    $docx = "$cartella\a.docx"; $zs = [IO.File]::Create($docx); $zip = New-Object IO.Compression.ZipArchive $zs, 'Create'
    function Add-Voce($n, [byte[]]$d) { $s = $zip.CreateEntry($n).Open(); $s.Write($d, 0, $d.Length); $s.Close() }
    Add-Voce '[Content_Types].xml' $ascii.GetBytes('<Types/>'); Add-Voce 'word/document.xml' $ascii.GetBytes('<w:document>ciao<w:ins w:author="Y"/></w:document>')
    Add-Voce 'docProps/core.xml' $ascii.GetBytes('<cp:coreProperties><dc:creator>Mario &amp; C</dc:creator></cp:coreProperties>'); Add-Voce 'word/media/image1.jpg' $finto; $zip.Dispose(); $zs.Close()
    $l = $M::Leggi($docx); Assert-Equal 'documento letto' 'True True True' "$($l -contains 'Autore: Mario & C') $([bool]($l -match 'image1.jpg: POSIZIONE')) $([bool]($l -match 'revisioni'))"
    $l = $M::Leggi($M::Pulisci($docx)); Assert-Equal 'documento pulito' '1 True' "$($l.Count) $($l[0] -match 'revisioni')"
    Assert-Errore 'tipo non supportato' { $M::Leggi($f1) }

    # Avvio automatico
    $A = [CosaFaIlMioPc.LettoreAvvii]
    Assert-Equal 'file dal comando' 'C:\A b\x.exe|C:\A b\x.exe' "$($A::FileDi('"C:\A b\x.exe" -q'))|$($A::FileDi('C:\A b\x.exe -q'))"
    $inc = $false; $v = $A::Leggi([ref]$inc); Assert-Equal 'avvii letti' 'True True' "$(($v | ? Origine -eq 2).Count -gt 0) $(($v | ? Origine -eq 3).Count -gt 10)"
    "avvii su questo PC: $($v.Count), incompleto: $inc"
    $z = New-Object CosaFaIlMioPc.ArchivioAvvii $cartella; Assert-Equal 'prima base senza avvisi' 0 $z.Confronta($v).Count
    $w = New-Object CosaFaIlMioPc.Avvio; $w.Nome = 'Nuovo'; $w.Comando = 'C:\n.exe'; $v.Add($w)
    $z = New-Object CosaFaIlMioPc.ArchivioAvvii $cartella; Assert-Equal 'avvio nuovo' 'Nuovo' "$($z.Confronta($v) | % Nome)"; Assert-Equal 'avvisa una volta' '0 True' "$($z.Confronta($v).Count) $($w.Nuovo)"

    # Strumenti
    $T = [CosaFaIlMioPc.Strumenti]
    Assert-Equal 'Base64' "cGVyY2jDqQ== perch$([char]0xE9)" "$($T::InBase64("perch$([char]0xE9)")) $($T::DaBase64('cGVyY2jDqQ'))"
    Assert-Errore 'Base64 non valido' { $T::DaBase64('a*b') }
    Assert-Equal 'hash' $true ($T::Hash('abc') -match 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad')
    Assert-Equal 'JSON' '{|  "a": [|    1.50,|    "x\n",|    {}|  ]|}' ($T::FormattaJson('{"a":[1.50,"x\n",{}]}') -replace "`r`n", '|')
    foreach ($male in '{"a":1,}', '[1 2]', '01', "{'a':1}", '{"a":1} x', '', '["a') { Assert-Errore "JSON rifiutato: $male" { $T::FormattaJson($male) } }
    $j = $T::Jwt('eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIiwiZXhwIjoxODAwMDAwMDAwfQ.x'); Assert-Equal 'JWT' 'True True' "$($j -match '"HS256"') $($j -match 'Scade: .*2027')"
    $pw = 1..50 | % { $T::Password(20) }; Assert-Equal 'password diverse' '50 20' "$(($pw | Select-Object -Unique).Count) $($pw[0].Length)"
} finally { Remove-Item -LiteralPath $cartella -Recurse -Force }
if ($script:errori) { "$($script:errori) prove fallite"; exit 1 } else { 'Tutte le prove superate' }
