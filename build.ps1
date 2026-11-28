$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler was not found.'
}

$source = Join-Path $PSScriptRoot 'SteamLink.cs'
$startupSource = Join-Path $PSScriptRoot 'StartupRegistration.cs'
$icon = Join-Path $PSScriptRoot 'SteamLinkTray.ico'
$dist = Join-Path $PSScriptRoot 'dist'
$executable = Join-Path $dist 'SteamLink-Discord-Tray.exe'
[void][IO.Directory]::CreateDirectory($dist)

& $compiler /nologo /utf8output /target:winexe /optimize+ /codepage:65001 `
    "/out:$executable" "/win32icon:$icon" /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll $source $startupSource
if ($LASTEXITCODE -ne 0) {
    throw "The C# compiler exited with code $LASTEXITCODE."
}

Write-Output $executable
