param([switch]$Test, [switch]$Smoke, [switch]$Run)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 on Windows x64.' }
    New-Item -ItemType Directory -Force -Path 'obj','bin' | Out-Null
    $flags = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/warn:4','/warnaserror+',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll')
    & $compiler @flags /out:obj\IconBuilder.exe tools\IconBuilder.cs
    if ($LASTEXITCODE) { throw 'Icon builder compilation failed.' }
    & .\obj\IconBuilder.exe obj\SnapLite.ico
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $src = (Get-ChildItem -LiteralPath src -Recurse -Filter '*.cs').FullName
    $flags += @('/win32manifest:src\app.manifest', '/win32icon:obj\SnapLite.ico')
    & $compiler @flags /target:winexe /out:bin\SnapLite.exe $src
    if ($LASTEXITCODE) { throw 'Compilation failed. Exit the running tray app before rebuilding.' }
    Write-Host "Built $PSScriptRoot\bin\SnapLite.exe"
    if ($Test -or $Smoke) {
        $suite = (Get-ChildItem -LiteralPath tests -Recurse -Filter '*.cs').FullName
        & $compiler @flags /target:exe /main:SnapLite.Tests /out:obj\SnapLite.Tests.exe $src $suite
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        if ($Smoke) { & .\obj\SnapLite.Tests.exe --smoke }
        else { & .\obj\SnapLite.Tests.exe }
        if ($LASTEXITCODE) { throw 'Tests failed.' }
    }
    if ($Run) { Start-Process -FilePath "$PSScriptRoot\bin\SnapLite.exe" -WindowStyle Hidden }
}
finally { Pop-Location }
