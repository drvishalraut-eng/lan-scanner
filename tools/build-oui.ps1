# Builds Resources\oui.gz: one "XXXXXX<TAB>Vendor" line per 24-bit OUI (MA-L), gzip-compressed.
# Accepts the IEEE oui.csv or Wireshark's manuf file (generated from the IEEE registries), as a URL or a local path.
param(
    [string]$Source = "https://www.wireshark.org/download/automated/data/manuf",
    [string]$Output = (Join-Path $PSScriptRoot "..\Resources\oui.gz")
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$path = $Source
if ($Source -match '^https?://') {
    $path = Join-Path ([IO.Path]::GetTempPath()) "oui-source.txt"
    Invoke-WebRequest -Uri $Source -OutFile $path -UseBasicParsing
}

if ((Get-Content $path -TotalCount 1) -match '^Registry,') {
    $entries = Import-Csv $path | ForEach-Object { [pscustomobject]@{ Prefix = $_.Assignment; Name = $_.'Organization Name' } }
} else {
    $entries = Get-Content $path -Encoding UTF8 | Where-Object { $_ -match '^([0-9A-Fa-f]{2}[:-]){2}[0-9A-Fa-f]{2} *\t' } | ForEach-Object {
        $columns = $_ -split "`t"
        [pscustomobject]@{ Prefix = $columns[0].Trim() -replace '[:-]', ''; Name = if ($columns.Count -gt 2 -and $columns[2]) { $columns[2] } else { $columns[1] } }
    }
}

$suffix = '[\s,.]+(inc|incorporated|corp|corporation|co|company|ltd|limited|llc|l\.l\.c|gmbh|ag|sa|s\.a|bv|b\.v|oy|ab|plc|pty|srl|s\.r\.l|sas|spa|s\.p\.a|kg|nv|as|a/s|kk|k\.k)\.?$'
$lines = $entries | ForEach-Object {
    $name = ($_.Name -replace '\s+', ' ').Trim()
    do {
        $previous = $name
        $name = ($name -replace $suffix, '').Trim(' ', ',', '.')
    } while ($name -ne $previous)
    if ($name.Length -gt 40) { $name = $name.Substring(0, 40).Trim() }
    if ($_.Prefix -match '^[0-9A-Fa-f]{6}$' -and $name) { "$($_.Prefix.ToUpper())`t$name" }
} | Sort-Object -Unique

New-Item -ItemType Directory -Force (Split-Path $Output) | Out-Null
$file = [IO.File]::Create($Output)
$gzip = New-Object IO.Compression.GZipStream($file, [IO.Compression.CompressionLevel]::Optimal)
$bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n") + "`n")
$gzip.Write($bytes, 0, $bytes.Length)
$gzip.Dispose()
$file.Dispose()
"Wrote $($lines.Count) vendors to $Output ($((Get-Item $Output).Length) bytes)"
