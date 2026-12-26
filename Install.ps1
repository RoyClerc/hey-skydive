$ErrorActionPreference = 'Stop'
$folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'HeySkydive'
$exe = Join-Path $folder 'HeySkydive.exe'
foreach ($file in 'HeySkydive.exe','Lees mij.txt') {
    if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $file) -PathType Leaf)) { throw "Bestand ontbreekt: $file" }
}
$all = Get-Process -Name HeySkydive -ErrorAction SilentlyContinue
if ($all | Where-Object { $_.Path -ne $exe }) { throw 'Sluit eerst de losse versie van Hey Skydive af.' }
$running = $all | Where-Object { $_.Path -eq $exe }
$null = New-Item -ItemType Directory -Path $folder -Force
if ($running) {
    Start-Process -FilePath $exe -ArgumentList '--stop' -WindowStyle Hidden -Wait
    $running | Wait-Process -Timeout 10
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HeySkydive.exe') -Destination $exe -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Lees mij.txt') -Destination $folder -Force
Start-Process -FilePath $exe -ArgumentList '--setup' -WindowStyle Normal
Write-Output 'Hey Skydive is geinstalleerd. Kies in de app of je wilt starten bij Windows-aanmelding. Annuleren behoudt de bestaande keuze.'
