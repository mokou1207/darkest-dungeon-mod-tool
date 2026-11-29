param(
    [string]$Version = "2.1.4",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root "artifacts"
$publish = Join-Path $artifacts "publish"
$zipName = "DarkestDungeonModTool-v$Version-$Runtime.zip"
$zipPath = Join-Path $artifacts $zipName

Push-Location $root
try {
    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    New-Item -ItemType Directory -Path $publish -Force | Out-Null

    dotnet publish "src/DarkestDungeonModTool.App/DarkestDungeonModTool.App.csproj" `
        -c Release -r $Runtime --self-contained false `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None -p:DebugSymbols=false `
        -o $publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
    if (-not (Test-Path (Join-Path $publish "DarkestDungeonModTool.exe"))) {
        throw "publish output is missing DarkestDungeonModTool.exe"
    }

    Copy-Item README.md, LICENSE, NOTICE, CHANGELOG.md $publish -Force
    Compress-Archive -Path (Join-Path $publish "*") -DestinationPath $zipPath -Force

    $hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
    "$hash  $zipName" | Set-Content (Join-Path $artifacts "SHA256SUMS.txt") -Encoding ascii
    Write-Host "Created: $zipPath"
    Write-Host "SHA256:  $hash"
}
finally {
    Pop-Location
}
