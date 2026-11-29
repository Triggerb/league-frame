param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $publishDirectory = Join-Path $PSScriptRoot 'release/publish-win-x64'
    $packageName = "LeagueFrame-$Version-win-x64"
    $packageDirectory = Join-Path $PSScriptRoot "release/$packageName"
    New-Item -ItemType Directory -Force $packageDirectory | Out-Null
    dotnet publish LeagueFrame.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None -p:DebugSymbols=false "-p:Version=$Version" -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

    # Copy only the executable and public instructions, never user settings or logs.
    $executable = Join-Path $packageDirectory 'LeagueFrame.exe'
    Copy-Item -LiteralPath (Join-Path $publishDirectory 'LeagueFrame.exe') -Destination $executable -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'QUICKSTART.txt') -Destination $packageDirectory -Force
    $checksum = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $packageDirectory 'SHA256SUMS.txt') -Value "$checksum  LeagueFrame.exe" -Encoding ascii
    $archive = Join-Path $PSScriptRoot "release/$packageName.zip"
    Compress-Archive -LiteralPath $executable,(Join-Path $packageDirectory 'QUICKSTART.txt'),(Join-Path $packageDirectory 'SHA256SUMS.txt') -DestinationPath $archive -Force
    $archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$archive.sha256" -Value "$archiveHash  $packageName.zip" -Encoding ascii
    Write-Output "Ready to share: $archive"
} finally { Pop-Location }
