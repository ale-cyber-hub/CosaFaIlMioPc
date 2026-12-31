# Rigenera dati\intervalli.txt dagli elenchi pubblicati dalle aziende. Serve solo a chi sviluppa: l'app non lo usa.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot '..\Carica.ps1')
$altri = '(ospita servizi di altri)'
function Get-Lista($u) { Invoke-RestMethod -UseBasicParsing -TimeoutSec 60 $u }
function Get-Google($u) { (Get-Lista $u).prefixes | ForEach-Object { if ($_.ipv4Prefix) { $_.ipv4Prefix } else { $_.ipv6Prefix } } }
$fonti = [ordered]@{}
$fonti["Cloudflare $altri"] = @('v4', 'v6' | ForEach-Object { (Get-Lista "https://www.cloudflare.com/ips-$_") -split '\s+' })
$aws = Get-Lista 'https://ip-ranges.amazonaws.com/ip-ranges.json'
$fonti["Amazon $altri"] = @(($aws.prefixes | Where-Object service -eq 'AMAZON').ip_prefix) + @(($aws.ipv6_prefixes | Where-Object service -eq 'AMAZON').ipv6_prefix)
$fonti['Google'] = @(Get-Google 'https://www.gstatic.com/ipranges/goog.json')
$fonti["Google Cloud $altri"] = @(Get-Google 'https://www.gstatic.com/ipranges/cloud.json')
$fastly = Get-Lista 'https://api.fastly.com/public-ip-list'
$fonti["Fastly $altri"] = @($fastly.addresses) + @($fastly.ipv6_addresses)
$github = Get-Lista 'https://api.github.com/meta'
$fonti['GitHub (Microsoft)'] = @('web', 'api', 'git', 'packages', 'pages' | ForEach-Object { $github.$_ })
$fonti['Microsoft'] = @((Get-Lista "https://endpoints.office.com/endpoints/worldwide?clientrequestid=$([Guid]::NewGuid())") | ForEach-Object { $_.ips })
$fonti['Anthropic'] = @('160.79.104.0/23')

$tutti = foreach ($nome in $fonti.Keys) {
    $validi = @($fonti[$nome] | Where-Object { $_ -match '^[0-9a-fA-F.:]+/\d+$' } | Select-Object -Unique)
    if (-not $validi) { throw "Elenco vuoto: $nome" }
    foreach ($c in $validi) { [pscustomobject]@{ Cidr = $c; Nome = $nome; Bit = [int]$c.Split('/')[1] } }
}
# Dal piu' ampio al piu' preciso: si salta cio' che e' gia' coperto dalla stessa azienda.
$indice = New-Object CosaFaIlMioPc.Intervalli
$righe = foreach ($v in $tutti | Sort-Object Bit, Nome, Cidr) {
    if ($indice.Trova([Net.IPAddress]::Parse($v.Cidr.Split('/')[0])) -ceq $v.Nome) { continue }
    $indice.Aggiungi($v.Cidr, $v.Nome); "$($v.Cidr)`t$($v.Nome)"
}
$testa = "# Generato da strumenti\AggiornaIntervalli.ps1 il $(Get-Date -Format yyyy-MM-dd)"
[IO.File]::WriteAllLines([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\dati\intervalli.txt')), [string[]](@($testa) + $righe))
"$($righe.Count) intervalli"; $righe | Group-Object { $_.Split("`t")[1] } | ForEach-Object { "$($_.Count)  $($_.Name)" }
