$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$speech = Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Recurse -Filter System.Speech.dll | Select-Object -First 1
$refs = @($speech.FullName, "$fx\WPF\UIAutomationClient.dll", "$fx\WPF\UIAutomationTypes.dll", "$fx\WPF\WindowsBase.dll", 'System.Windows.Forms.dll', 'System.Drawing.dll')
$argsForCompiler = @($refs | ForEach-Object { "/reference:$_" }) + @('/reference:Microsoft.CSharp.dll')
Push-Location $PSScriptRoot
try {
    & "$fx\csc.exe" /nologo /target:exe /platform:x64 /optimize+ @argsForCompiler /out:Test.exe Wake.cs Tests.cs Skydive.cs Capture.cs MicIcon.cs Startup.cs
    if ($LASTEXITCODE) { throw 'Failed to build the test program.' }
    if (Test-Path .\Listener.cs) {
        & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ @argsForCompiler /out:HeySkydive.exe Wake.cs Listener.cs Skydive.cs Capture.cs MicIcon.cs Startup.cs
        if ($LASTEXITCODE) { throw 'Failed to build Hey Skydive.' }
    }
} finally {
    Pop-Location
}
