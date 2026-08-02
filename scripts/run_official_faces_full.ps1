param(
  [double]$DetThresh = 0.45,
  [double]$OnlineThresh = 0.64
)

$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $ScriptDir
Set-Location $Root

$RunDir = Join-Path $Root "logs"
New-Item -ItemType Directory -Force -Path $RunDir | Out-Null

$Started = Get-Date -Format "yyyyMMdd-HHmmss"
$DetectLog = Join-Path $RunDir "detect_official_dml_t$($DetThresh.ToString('0.00').Replace('.',''))_$Started.log"
$StatusPath = Join-Path $RunDir "status_official_dml_t$($DetThresh.ToString('0.00').Replace('.',''))_$Started.json"
$InputPath = Join-Path $Root "data\fnos_photos_all.jsonl"
$OutDir = Join-Path $Root "outputs\face_all_fnos_official_dml640_t$($DetThresh.ToString('0.00').Replace('.',''))_online_t$($OnlineThresh.ToString('0.00').Replace('.',''))"

function Write-Status($stage, $extra = @{}) {
  $status = [ordered]@{
    stage = $stage
    updatedAt = (Get-Date).ToString("s")
    inputPath = $InputPath
    outDir = $OutDir
    detectLog = $DetectLog
    statusPath = $StatusPath
    detThresh = $DetThresh
    onlineThresh = $OnlineThresh
  }
  foreach ($key in $extra.Keys) {
    $status[$key] = $extra[$key]
  }
  $status | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 -Path $StatusPath
}

if (!(Test-Path $InputPath)) {
  Write-Status "error" @{ error = "Missing input file"; missingPath = $InputPath }
  throw "Missing input file: $InputPath"
}

$PhotoCount = (Get-Content -Path $InputPath | Measure-Object -Line).Lines
Write-Status "detecting" @{ photoCount = $PhotoCount }

$Python = Join-Path $Root ".venv\Scripts\python.exe"
if (!(Test-Path $Python)) {
  $Python = "python"
}

$oldErrorActionPreference = $ErrorActionPreference
$ErrorActionPreference = "Continue"
& $Python .\scripts\face_detect_batch.py `
  --input $InputPath `
  --out-dir $OutDir `
  --model-name face-model-1.0.1 `
  --model-root .\models `
  --providers DmlExecutionProvider,CPUExecutionProvider `
  --det-size 640 `
  --det-thresh $DetThresh `
  --cluster-method online `
  --online-thresh $OnlineThresh `
  --cluster-min-samples 5 `
  --annotate-limit 300 `
  --status-path $StatusPath `
  --status-every 50 `
  2>&1 | Tee-Object -FilePath $DetectLog
$exitCode = $LASTEXITCODE
$ErrorActionPreference = $oldErrorActionPreference

if ($exitCode -ne 0) {
  Write-Status "error" @{ photoCount = $PhotoCount; exitCode = $exitCode }
  exit $exitCode
}

Write-Status "done" @{ photoCount = $PhotoCount }
