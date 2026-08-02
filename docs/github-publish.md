# GitHub Publishing Checklist

Use this checklist before the first public upload.

## Suggested Repository

- Name: `fnos-photo-face-offload`
- Description: `Offload fnOS Photos face recognition from a low-power NAS to a Windows PC with optional DirectML GPU acceleration.`
- License: MIT
- Visibility: Public, only after the checks below pass

## Before Commit

Run these local checks:

```powershell
git status --short --ignored
rg -n "<your-nas-host>|<your-username>|<your-phone>|password|token|cookie|Authorization|AccessToken|authx|\\\\[0-9]" -S .
py -3.14 -m py_compile scripts\face_detect_batch.py scripts\make_cluster_sheets.py scripts\import_filtered_faces_remote.py
```

If `pytest` is installed:

```powershell
py -3.14 -m pytest -q
```

Confirm that Git only tracks public-safe files. The following should not be committed:

- `config.local.json`, `.env`, `appsettings.local.json`, or private signer files
- real photos, videos, thumbnails, face previews, embeddings, or result JSON
- `data/fnos_photos_all.jsonl`
- model files under `models/`
- NAS databases or database backups
- `dist/`, `release/`, `.venv/`, `bin/`, `obj/`, and caches

## First Commit

```powershell
git add .
git status --short
git commit -m "Prepare fnOS photo face offload project"
```

## Create GitHub Repository

Create an empty GitHub repository named `fnos-photo-face-offload`. Do not add a README, license, or `.gitignore` on GitHub because this project already has them locally.

Then connect and push:

```powershell
git branch -M main
git remote add origin https://github.com/<your-github-name>/fnos-photo-face-offload.git
git push -u origin main
```

## Build Release Zip

```powershell
.\scripts\package_release.ps1
```

Upload this file to a GitHub Release:

```text
release/fnos-photo-face-offload-windows.zip
```

Release title suggestion:

```text
fnOS Photo Face Offload for Windows
```

Release notes suggestion:

```text
Initial Windows launcher package.

- Provides a GUI wrapper for dependency installation, model selection, photo index selection, detection, status refresh, and preview generation.
- Does not include private NAS data, photos, credentials, recognition results, or model files.
- Requires Windows and Python 3.11+.
```

## Final Manual Review

Before making the repository public, open GitHub in a browser and check:

- README first screen explains the Release zip path clearly.
- No private NAS hostnames, IPs, usernames, passwords, tokens, cookies, SMB paths, or local machine paths are visible.
- No real personal photos, face previews, recognition results, or databases are uploaded.
- The Release zip contains only the launcher, scripts, docs, empty data/model/output/log directories, and public text files.
