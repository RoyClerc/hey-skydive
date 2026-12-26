$ErrorActionPreference = 'Stop'
$folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'HeySkydive'
$exe = Join-Path $folder 'HeySkydive.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Hey Skydive.lnk'
if (Test-Path -LiteralPath $shortcut) {
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($shortcut)
    if ($link.TargetPath -eq $exe -and !$link.Arguments -and !((Get-Item -LiteralPath $shortcut).Attributes -band [IO.FileAttributes]::ReparsePoint)) { Remove-Item -LiteralPath $shortcut }
}
$running = Get-Process -Name HeySkydive -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) {
    Start-Process -FilePath $exe -ArgumentList '--stop' -WindowStyle Hidden -Wait
    $running | Wait-Process -Timeout 10
}
# Include the old guide and preference filenames when uninstalling an upgraded copy.
foreach ($file in @('HeySkydive.exe','status.txt','microfoon.txt','laatste-start.txt','microfoon-vorm.dat','alleen-openen.txt','automatisch-toestaan.txt','gevoeligheid.txt','UserGuide.txt','Lees mij.txt')) {
    $path = Join-Path $folder $file
    if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
}
if ((Test-Path -LiteralPath $folder) -and !(Get-ChildItem -LiteralPath $folder -Force)) {
    Remove-Item -LiteralPath $folder
}
