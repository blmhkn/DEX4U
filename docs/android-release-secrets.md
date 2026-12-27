# Android Release Signing & GitHub Actions Secrets

Because **DEX4U Launcher** (`com.blmhkn.dex4u.launcher`) is proprietary (**All Rights Reserved** — see [`../LICENSE-LAUNCHER.md`](../LICENSE-LAUNCHER.md)), its source code and signing keystore are **never** stored in the public `DEX4U` repository.

## Required GitHub Secrets (Private Android Build Repository)

Store these four secrets under **Settings → Secrets and variables → Actions** in your private Android repository:

| Secret Name | Description |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | Base64-encoded production PKCS12 keystore (`dex4u-release.jks`). |
| `ANDROID_KEYSTORE_PASSWORD` | Keystore password. |
| `ANDROID_KEY_PASSWORD` | Signing key password. |
| `ANDROID_KEY_ALIAS` | Key alias inside the keystore (e.g. `dex4u-release`). |

### Encoding Your Keystore (PowerShell)

Run locally and copy the output directly into GitHub Secrets without saving it inside any Git repository:

```powershell
[Convert]::ToBase64String([System.IO.File]::ReadAllBytes("path\to\dex4u-release.jks")) | Set-Clipboard
```

## Example Private CI Signing Step

```yaml
- name: Decode & Sign Production APK
  shell: pwsh
  env:
    ANDROID_KEYSTORE_BASE64: ${{ secrets.ANDROID_KEYSTORE_BASE64 }}
    DEX4U_KS_PASS: ${{ secrets.ANDROID_KEYSTORE_PASSWORD }}
    DEX4U_KEY_PASS: ${{ secrets.ANDROID_KEY_PASSWORD }}
    DEX4U_KEY_ALIAS: ${{ secrets.ANDROID_KEY_ALIAS }}
  run: |
    $ks = Join-Path $env:RUNNER_TEMP "dex4u-release.jks"
    [IO.File]::WriteAllBytes($ks, [Convert]::FromBase64String($env:ANDROID_KEYSTORE_BASE64))
    try {
      & "$env:ANDROID_HOME\build-tools\35.0.0\apksigner.bat" sign `
        --ks $ks `
        --ks-pass env:DEX4U_KS_PASS `
        --key-pass env:DEX4U_KEY_PASS `
        --ks-key-alias $env:DEX4U_KEY_ALIAS `
        --out DEX4U-Launcher.apk aligned.apk
      if ($LASTEXITCODE -ne 0) { throw "apksigner sign failed" }
      & "$env:ANDROID_HOME\build-tools\35.0.0\apksigner.bat" verify --verbose --print-certs DEX4U-Launcher.apk
      if ($LASTEXITCODE -ne 0) { throw "apksigner verify failed" }
    } finally {
      Remove-Item $ks -Force -ErrorAction SilentlyContinue
    }
```

## Backup Policy

- Keep at least two offline/encrypted backups of `dex4u-release.jks` and its password (e.g., password manager + encrypted USB drive).
- If the production keystore is lost, future APK updates will have a different signing certificate and cannot upgrade existing installations without uninstalling first.
- Never commit `.jks`, `.keystore`, `.p12`, `.pfx`, or password backup files to Git.
