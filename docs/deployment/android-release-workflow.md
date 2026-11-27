# Android release workflow

The `Android Release APK` workflow runs automatically after every push to `main` and can also be started manually from GitHub Actions.

It builds the MAUI Android arm64 Release APK, increments the Android `ApplicationVersion` using the GitHub Actions run number, signs the APK with the production signing keystore, verifies the signature, stores a 30-day GitHub artifact, uploads the stable filename `BuildingManagement-latest.apk` to the site's Android download folder, and downloads the public URL again to compare SHA-256 before reporting success.

## Required GitHub Actions secrets

Configure these under **Repository → Settings → Secrets and variables → Actions → New repository secret**. Never commit their values or send them in chat.

| Secret | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | Base64 of the existing production Android release keystore (the same signing identity used for prior releases) |
| `ANDROID_KEYSTORE_PASSWORD` | Keystore password |
| `ANDROID_KEY_ALIAS` | Release key alias |
| `ANDROID_KEY_PASSWORD` | Release key password |
| `MONSTER_FTP_SERVER` | Monster ASP.NET FTP/explicit-FTPS server hostname, without credentials |
| `MONSTER_FTP_USERNAME` | FTP deployment username with write access to the site's `wwwroot/downloads/android` folder |
| `MONSTER_FTP_PASSWORD` | FTP deployment password |

The FTP action uses explicit FTPS on port 21 and writes only the APK into `wwwroot/downloads/android/`; it does not clean the remote folder. The public URL verified at the end is:

`https://building-management.runasp.net/downloads/android/BuildingManagement-latest.apk`

If a required secret is absent, the workflow stops before building or changing production files. A successful APK workflow updates the Android download only; it does not publish the MVC site or run database migrations.
