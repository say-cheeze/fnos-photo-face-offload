$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $ScriptDir
Set-Location $Root

dotnet publish .\launcher\FnosFaceOffload.Launcher\FnosFaceOffload.Launcher.csproj `
  -c Release `
  -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -o .\dist

if ($LASTEXITCODE -ne 0) {
  throw "dotnet publish failed"
}

Write-Host ""
Write-Host "Built: $Root\dist\FnosFaceOffload.exe"
