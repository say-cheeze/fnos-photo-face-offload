$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $ScriptDir
$ReleaseDir = Join-Path $Root "release"
$StageDir = Join-Path $ReleaseDir "fnos-photo-face-offload-windows"
$ZipPath = Join-Path $ReleaseDir "fnos-photo-face-offload-windows.zip"

Set-Location $Root

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build_exe.ps1

if (Test-Path $StageDir) {
  Remove-Item -LiteralPath $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $StageDir | Out-Null

Copy-Item .\dist\FnosFaceOffload.exe $StageDir
Copy-Item .\README.md,.\LICENSE,.\requirements.txt,.\config.example.json $StageDir
Copy-Item .\scripts $StageDir -Recurse
Copy-Item .\docs $StageDir -Recurse

New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "data") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "models\models\face-model-1.0.1") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "outputs") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "logs") | Out-Null

Set-Content -Encoding UTF8 -Path (Join-Path $StageDir "data\README.txt") -Value "Put fnos_photos_all.jsonl here, or choose it from the launcher."
Set-Content -Encoding UTF8 -Path (Join-Path $StageDir "models\models\face-model-1.0.1\README.txt") -Value "Put det.onnx, rec.onnx, and optional genderage.onnx here, or choose the model folder from the launcher."

if (Test-Path $ZipPath) {
  Remove-Item -LiteralPath $ZipPath -Force
}
Compress-Archive -Path (Join-Path $StageDir "*") -DestinationPath $ZipPath -Force

Write-Host ""
Write-Host "Release package:"
Write-Host $ZipPath
