# Privacy And Safety

Before publishing or opening a pull request, verify that the repository does not contain:

- NAS IP addresses, hostnames, usernames, passwords, API keys, tokens, cookies, or auth headers
- SMB paths such as `\\192.168.x.x\Photos`
- Local absolute paths from your own machine, including user-profile, desktop, project, and drive-specific folders
- Real photo indexes, thumbnails, photos, videos, face previews, embeddings, results, or NAS database backups
- Vendor model files unless you have the legal right to redistribute them

Suggested local scan:

```powershell
rg -n "<your-nas-host>|<your-username>|<your-phone>|password|token|cookie|Authorization|AccessToken|authx|\\\\[0-9]" -S .
```

Also check Git status before committing:

```powershell
git status --short
```

This repository should be initialized only after the working tree is clean of private files, so the first public commit has no sensitive history.
