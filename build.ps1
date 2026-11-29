param([switch]$Portable)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if ($Portable) {
        dotnet publish LeagueFrame.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release/portable
    } else {
        dotnet publish LeagueFrame.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o release/LeagueFrame
    }
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
} finally { Pop-Location }
