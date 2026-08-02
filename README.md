# fnOS Photo Face Offload

Offload fnOS / Feiniu Photos face recognition from a low-power NAS to a Windows PC, optionally using an NVIDIA GPU through ONNXRuntime DirectML.

> English summary for recruiters: This project moves an expensive NAS photo face-recognition workload to a Windows workstation. It exports a photo index, reads photos over SMB, runs face detection and embedding with ONNXRuntime providers, clusters faces locally, creates preview sheets for manual review, and supports a cautious dry-run import path back into the NAS Photos database.

## Quick Start

Most users should use the Windows release package:

1. Download `fnos-photo-face-offload-windows.zip` from GitHub Releases.
2. Unzip it anywhere with enough free disk space.
3. Double-click `FnosFaceOffload.exe`.
4. Use the launcher buttons to install dependencies, choose the photo index, choose the model folder, and start detection.

Python is still required, but normal users do not need to type PowerShell commands. The launcher can open the Python download page and run dependency installation for them.

Developers can clone the repository and use the scripts directly. See [Advanced Command-Line Installation](#advanced-command-line-installation).

## Problem

Some home NAS devices store large photo libraries but have weak CPUs. Running built-in AI face recognition directly on the NAS can be slow or fail on large libraries. This project keeps the NAS as the storage and database owner while moving the expensive inference workload to a stronger Windows PC.

The original development environment used a Windows PC with an RTX 3070. The workflow is not RTX-3070-specific: other NVIDIA GPUs, DirectML-compatible GPUs, or CPU-only environments can be used with the right ONNXRuntime provider settings.

## How It Works

1. Export or prepare a JSONL photo index.
2. Mount or access the NAS photo share over SMB.
3. Run face detection and embedding on the Windows PC.
4. Cluster face embeddings locally.
5. Generate preview sheets for manual review.
6. Optionally dry-run and import reviewed results back into the NAS Photos database.

```mermaid
flowchart LR
  NAS["fnOS / Feiniu NAS<br/>Photos library + database"] --> SMB["SMB photo share"]
  NAS --> Index["Photo index JSONL"]
  SMB --> PC["Windows PC<br/>CPU or NVIDIA GPU"]
  Index --> PC
  PC --> Detect["Face detection + embedding<br/>ONNXRuntime providers"]
  Detect --> Cluster["Face clustering"]
  Cluster --> Preview["Preview sheets"]
  Preview --> Review["Manual review"]
  Review --> Import["Dry-run + DB backup + import"]
  Import --> NAS
```

## Repository Contents

- `scripts/face_detect_batch.py` - batch detection, embeddings, status output, clustering
- `scripts/make_cluster_sheets.py` - preview/contact sheet generation
- `scripts/import_filtered_faces_remote.py` - cautious NAS-side import helper
- `scripts/run_official_faces_full.ps1` - Windows full-run wrapper
- `launcher/` - optional Windows WinForms launcher
- `samples/` - safe example photo index format
- `docs/` - architecture and safety notes
- `tests/` - basic public-repo safety checks

## What Is Not Included

This repository intentionally does not include:

- Real photos, videos, thumbnails, face crops, embeddings, or recognition results
- NAS databases or database backups
- Private NAS IP addresses, SMB paths, usernames, passwords, tokens, cookies, or local absolute paths
- fnOS web frontend assets or private request-signing code
- Vendor model files unless redistribution is explicitly allowed

## Requirements

- Windows 10 or Windows 11
- Python 3.11+ recommended
- PowerShell 5+ installed with Windows; normal users do not need to type PowerShell commands
- SMB access to the photo share
- ONNX face model files placed under `models/`
- Optional: NVIDIA GPU or another DirectML-compatible GPU
- Optional: Node.js 20+ for the Photos API export template
- Optional: SSH access to the NAS for database import

### GPU Notes

The recommended Windows provider is:

```text
DmlExecutionProvider,CPUExecutionProvider
```

DirectML can use many supported GPUs, including NVIDIA cards. If DirectML is unavailable, use CPU only:

```text
CPUExecutionProvider
```

CPU mode is slower but useful for testing and compatibility.

## Easiest Windows Usage

For non-developers, use the Windows release package:

1. Download and unzip `fnos-photo-face-offload-windows.zip`.
2. Double-click `FnosFaceOffload.exe`.
3. Click `Open Python Download` if Python is not installed.
4. Click `Install / Update Dependencies`.
5. Click `Choose Photo Index` and select your exported `fnos_photos_all.jsonl`.
6. Click `Choose Model Folder` and select the folder containing `det.onnx` and `rec.onnx`.
7. Click `Start Full Detection`.
8. Use `Refresh Status`, `Create Preview Sheets`, and `Open Latest Preview` from the same window.

The launcher runs the project scripts in the background. Users can complete the normal workflow without opening PowerShell.

To build the release package from source:

```powershell
.\scripts\package_release.ps1
```

The output is written to:

```text
release/fnos-photo-face-offload-windows.zip
```

The release zip intentionally does not include private NAS data, real photos, face results, credentials, or model files.

## Advanced Command-Line Installation

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m ensurepip --upgrade
.\.venv\Scripts\python.exe -m pip install -U pip
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe -m pip uninstall -y onnxruntime
.\.venv\Scripts\python.exe -m pip install --force-reinstall onnxruntime-directml
```

Check providers:

```powershell
.\.venv\Scripts\python.exe -c "import onnxruntime as ort; print(ort.get_available_providers())"
```

## Configuration

Copy the example config and edit it locally:

```powershell
Copy-Item config.example.json config.local.json
```

Do not commit `config.local.json`.

Expected private files:

```text
data/fnos_photos_all.jsonl
models/models/face-model-1.0.1/det.onnx
models/models/face-model-1.0.1/rec.onnx
models/models/face-model-1.0.1/genderage.onnx
```

## Photo Index Format

The detector expects one JSON object per line:

```json
{"id": 1, "photoUUID": "00000000-0000-4000-8000-000000000001", "fileName": "IMG_0001.jpg", "filePath": "/volume/photos/IMG_0001.jpg", "smbPath": "\\\\NAS-EXAMPLE\\Photos\\IMG_0001.jpg", "width": 4000, "height": 3000}
```

See `samples/photo_index.example.jsonl` for a safe example. The sample paths are placeholders and do not include real photos.

## Advanced Command-Line Detection

```powershell
.\scripts\run_official_faces_full.ps1 -DetThresh 0.45 -OnlineThresh 0.64
```

Progress is written to:

```text
logs/status_*.json
```

Outputs are written under:

```text
outputs/
```

## Optional Windows Launcher

Build:

```powershell
.\scripts\build_exe.ps1
```

Run:

```text
dist/FnosFaceOffload.exe
```

The launcher starts scripts in this repository. It does not bundle private models, photo indexes, outputs, or credentials.

## Preview Sheets

After detection:

```powershell
.\.venv\Scripts\python.exe .\scripts\make_cluster_sheets.py `
  --results .\outputs\face_all_fnos_official_dml640_t045_online_t064\results.json `
  --out-dir .\outputs\cluster_sheets_top `
  --top 80 `
  --per-cluster 30 `
  --rank-by-filtered `
  --min-score 0.65 `
  --min-short 80
```

Recommended README screenshot locations:

- `docs/screenshots/launcher.png`
- `docs/screenshots/status-json.png`
- `docs/screenshots/preview-sheets-redacted.png`

Use only redacted or synthetic images. Do not publish real faces.

## Import Back To NAS

Database import is intentionally separate from detection.

Before importing:

1. Review preview sheets.
2. Back up the NAS Photos database.
3. Run the importer with `--dry-run`.
4. Import only filtered clusters.
5. Restart or refresh the Photos service if required.

This project includes helper scripts, but the exact database path and service names may differ across fnOS versions. Treat import as an advanced operation.

## Small-Scale Test Mode

This repository does not ship real photos. To run a local smoke test:

1. Put one or two self-owned or public-domain images in `samples/photos/`.
2. Edit `samples/photo_index.example.jsonl` so each `smbPath` points to those local files.
3. Run `scripts/face_detect_batch.py` with `--input samples/photo_index.example.jsonl` and a CPU provider if you do not have DirectML.

Example:

```powershell
.\.venv\Scripts\python.exe .\scripts\face_detect_batch.py `
  --input .\samples\photo_index.example.jsonl `
  --out-dir .\outputs\sample-run `
  --model-name face-model-1.0.1 `
  --model-root .\models `
  --providers CPUExecutionProvider `
  --max-photos 2
```

## Basic Tests

```powershell
.\.venv\Scripts\python.exe -m pip install -r requirements-dev.txt
.\.venv\Scripts\python.exe -m pytest -q
```

The included tests check public sample structure and common private-pattern leaks. They do not validate recognition accuracy.

## FAQ

### Do I need an RTX 3070?

No. The original development machine used an RTX 3070, but the workflow depends on ONNXRuntime providers. Other DirectML-compatible GPUs or CPU-only mode can work.

### Why uninstall `onnxruntime` after installing dependencies?

Some packages install CPU-only `onnxruntime`, which can hide `onnxruntime-directml`. Reinstalling `onnxruntime-directml` restores `DmlExecutionProvider`.

### Does normal detection require SSH?

No. Detection reads photos from SMB and writes local outputs. SSH is only needed for optional NAS database import or maintenance tasks.

### Can I commit my model files?

Only if you have the legal right to redistribute them. This repository assumes users provide their own models locally.

### Can I publish benchmark numbers?

Only publish numbers you measured in a reproducible way. Do not invent performance, user counts, or production usage.

## Privacy And Safety

See `docs/safety.md`.

Short version:

- Never commit real photos, videos, face previews, embeddings, results, or NAS databases.
- Never commit real NAS hostnames, IPs, usernames, passwords, tokens, cookies, or SMB paths.
- Keep imports dry-run-first and database-backup-first.

## Current Limitations

- fnOS Photos database schemas may change across versions.
- API export requires a local request signer that is not included.
- Official model redistribution may be restricted.
- Clustering still requires manual review.
- The launcher is a convenience wrapper, not a full installer.

## Roadmap

- Safer interactive import workflow
- Better provider detection and fallback messages
- More automated tests with public-domain sample images
- Redacted UI screenshots
- Optional package/release build for Windows

## Publishing Notes

Before publishing, read `docs/github-publish.md` and confirm the checklist yourself. This repository should be published only after you verify that no private NAS data, credentials, photos, face results, or model files are included.

## License

MIT License. See `LICENSE`.

The license covers this repository's code only. It does not grant rights to photos, NAS data, fnOS assets, or third-party model files.
