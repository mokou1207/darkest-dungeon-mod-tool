param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    dotnet restore DarkestDungeonModTool.sln
    dotnet build DarkestDungeonModTool.sln -c $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
    dotnet run --project tests/CoreTests/CoreTests.csproj -c $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw "tests failed with exit code $LASTEXITCODE" }
}
finally {
    Pop-Location
}
