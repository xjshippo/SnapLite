param([switch]$Test, [switch]$Smoke, [switch]$Run, [string]$OutputDir = 'bin')
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 on Windows x64.' }
    New-Item -ItemType Directory -Force -Path 'obj',$OutputDir | Out-Null
    if (!(Get-Command g++.exe -ErrorAction SilentlyContinue) -or !(Get-Command windres.exe -ErrorAction SilentlyContinue)) {
        throw 'Install MSYS2 UCRT64 GCC and add its bin directory to PATH.'
    }
    $flags = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/warn:4','/warnaserror+',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll')
    & $compiler @flags /out:obj\IconBuilder.exe tools\IconBuilder.cs
    if ($LASTEXITCODE) { throw 'Icon builder compilation failed.' }
    & .\obj\IconBuilder.exe obj\SnapLite.ico
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $src = (Get-ChildItem -LiteralPath src -Recurse -Filter '*.cs').FullName
    $flags += @('/win32manifest:src\app.manifest', '/win32icon:obj\SnapLite.ico')
    & windres.exe -c 65001 src/Native/SnapLite.rc -O coff -o obj/resources.o
    if ($LASTEXITCODE) { throw 'Resource compilation failed.' }
    function Build-SnapPair([string]$dir, [bool]$integration) {
        $csharp = @()
        $native = @()
        if ($integration) {
            $csharp += '/define:SNAP_TEST'
            $native += '-DSNAP_TEST'
        }
        & $compiler @flags @csharp /target:winexe "/out:$dir\SnapLite.Editor.exe" $src
        if ($LASTEXITCODE) { throw 'Editor compilation failed.' }
        & g++.exe @native -std=c++17 -Os -Wall -Wextra -Wno-missing-field-initializers -Werror -fno-exceptions -fno-rtti -municode -mwindows -static -s src/Native/Tray.cpp obj/resources.o -o "$dir\SnapLite.exe" -ldwmapi -lgdi32 -lshell32 -ladvapi32 -lmsimg32 -lshcore
        if ($LASTEXITCODE) { throw 'Tray compilation failed. Exit the running app before rebuilding.' }
        Write-Host "Built $dir\SnapLite.exe + SnapLite.Editor.exe"
    }
    Build-SnapPair $OutputDir $false
    if ($Test -or $Smoke) {
        $suite = (Get-ChildItem -LiteralPath tests -Recurse -Filter '*.cs').FullName
        & $compiler @flags /target:exe /main:SnapLite.Tests /out:obj\SnapLite.Tests.exe $src $suite
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        if ($Smoke) { & .\obj\SnapLite.Tests.exe --smoke }
        else { & .\obj\SnapLite.Tests.exe }
        if ($LASTEXITCODE) { throw 'Tests failed.' }
        if ($Smoke) {
            New-Item -ItemType Directory -Force -Path 'obj\integration' | Out-Null
            Build-SnapPair 'obj\integration' $true
            & .\tests\NativeSmoke.ps1
        }
    }
    if ($Run) { Start-Process -FilePath (Join-Path $OutputDir 'SnapLite.exe') -WindowStyle Hidden }
}
finally { Pop-Location }
