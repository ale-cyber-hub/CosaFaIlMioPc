# Compila in memoria i sorgenti (nessun .exe: Smart App Control bloccherebbe quelli non firmati).
$ErrorActionPreference = 'Stop'
$sorgente = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter *.cs | Sort-Object Name |
    ForEach-Object { [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8) }) -join "`r`n"
Add-Type -TypeDefinition $sorgente -ReferencedAssemblies System, System.Core, System.Drawing, System.Management, System.Windows.Forms, System.IO.Compression, Microsoft.CSharp
