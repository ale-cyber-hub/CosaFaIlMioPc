# Crea dist\CosaFaIlMioPc.exe: un solo file portatile, con il compilatore gia' incluso in Windows.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\Carica.ps1')
$radice = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$dist = Join-Path $radice 'dist'; [void](New-Item -ItemType Directory -Force $dist)
$exe = Join-Path $dist 'CosaFaIlMioPc.exe'; $ico = Join-Path $dist 'icona.ico'

# Icona .ico con piu' misure, disegnata dallo stesso codice dell'app
$png = foreach ($lato in 16, 32, 48, 256) {
    $b = [CosaFaIlMioPc.Tema]::Disegno($lato); $m = New-Object IO.MemoryStream
    $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
    [pscustomobject]@{ Lato = $lato; Dati = $m.ToArray() }
}
$w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
try {
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$png.Count); $pos = 6 + 16 * $png.Count
    foreach ($p in $png) {
        $l = [byte]($p.Lato % 256)
        $w.Write($l); $w.Write($l); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p.Dati.Length); $w.Write([uint32]$pos)
        $pos += $p.Dati.Length
    }
    foreach ($p in $png) { $w.Write([byte[]]$p.Dati) }
} finally { $w.Close() }

& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 `
    "/out:$exe" "/win32icon:$ico" "/resource:$radice\dati\intervalli.txt,intervalli.txt" "/resource:$radice\dati\produttori.txt,produttori.txt" /main:CosaFaIlMioPc.Applicazione `
    /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll "$radice\src\*.cs" "$PSScriptRoot\InfoExe.cs"
if ($LASTEXITCODE) { throw "Compilazione non riuscita ($LASTEXITCODE)" }
Remove-Item $ico
"$exe  $([Math]::Round((Get-Item $exe).Length / 1KB)) KB"
"SHA256 $((Get-FileHash $exe).Hash)"
