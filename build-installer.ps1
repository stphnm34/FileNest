# Builds installer\Output\FileNest-Setup-<version>.exe
# Needs the .NET 8 SDK and Inno Setup 6.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$dotnet = "$env:ProgramFiles\dotnet\dotnet.exe"
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found. Install it with: winget install JRSoftware.InnoSetup' }

# 1. One self-contained FileNest.exe, so target PCs do not need .NET.
& $dotnet publish "$root\FileNest.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o "$root\publish" --source https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw 'Publishing the app failed.' }

# 2. Wrap it in the setup wizard.
& $iscc "$root\installer\FileNest.iss"
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }

Get-ChildItem "$root\installer\Output\*.exe" | Select-Object FullName, Length
