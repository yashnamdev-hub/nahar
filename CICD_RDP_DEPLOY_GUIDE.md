# CI/CD Deployment Guide — Nahar Developers DMS (GitHub Actions -> Windows RDP Server)

This repository is configured with a two-stage GitHub Actions pipeline in `.github/workflows/deploy.yml`:
1. **`build` job (`windows-latest`)**: Compiles the Angular production bundle (`dist/mc-dms-frontend/browser`) and publishes the self-contained `.NET 10` API (`win-x64`) on GitHub's cloud runner.
2. **`deploy` job (`[self-hosted, windows]`)**: Runs on a lightweight GitHub Actions Self-Hosted Runner installed on your Windows RDP server, safely syncs files to IIS via `scripts/deploy/deploy-rdp.ps1`, preserves `Uploads/`, `logs/`, and `appsettings.Production.json`, and restarts IIS AppPools cleanly.

> Because the self-hosted runner connects **outbound over HTTPS** from your RDP server to GitHub, you do **not** need to open SSH, WinRM, or WebDeploy ports on your firewall.

---

## Step 1: Create `nahar` Repo on GitHub & Push

1. Sign in to `https://github.com/yashnamdev-hub` and create a **new Private repository** named **`nahar`** (do **not** initialize with README or `.gitignore`, since those are already committed locally).
2. From this project folder (`d:\yash_atishay\MC_Ludhiana - Copy`), push your local commit:
   ```powershell
   git remote add origin https://github.com/yashnamdev-hub/nahar.git
   git branch -M main
   git push -u origin main
   ```

---

## Step 2: One-Time Setup on Your Windows RDP Server

1. **Install Prerequisites on the RDP Server** (skip any already installed):
   - **IIS** with **URL Rewrite Module 2.1** (required by `src/mc-dms-frontend/public/web.config` for Angular routes)
   - **.NET 10 Hosting Bundle** (provides `AspNetCoreModuleV2` in IIS for `src/MC.DMS.Api/web.config`)
   - **Tesseract OCR** (`C:\Program Files\Tesseract-OCR`) + Python 3.10+ & **NSSM** (if running `ocr-service` on port `8500`)
2. **Create Deployment Folders & IIS Sites**:
   - Frontend IIS site root (example): `C:\inetpub\nahar-dms\frontend` (dedicated AppPool: **No Managed Code**, e.g. `NaharFrontendPool`)
   - API IIS site root (example): `C:\inetpub\nahar-dms\api` (dedicated AppPool: **No Managed Code**, e.g. `NaharApiPool`)
   - Grant the IIS AppPool identity (`IIS AppPool\NaharApiPool`) **Modify** permissions on `C:\inetpub\nahar-dms\api\Uploads` and `C:\inetpub\nahar-dms\api\logs`.
3. **Configure Production Secrets**:
   - Either place `appsettings.Production.json` directly inside `C:\inetpub\nahar-dms\api\` (based on `src/MC.DMS.Api/appsettings.Production.json.example`) — `deploy-rdp.ps1` preserves it on every deploy — **OR** store the full JSON in a GitHub Secret named `APPSETTINGS_PRODUCTION_JSON` so CI/CD keeps it updated automatically.

---

## Step 3: Install GitHub Self-Hosted Runner on the RDP Server

1. On GitHub, open **`https://github.com/yashnamdev-hub/nahar/settings/actions/runners/new`**.
2. Select **Windows (x64)** and run the commands shown there in an **Administrator PowerShell** on your RDP server (for example under `C:\actions-runner`).
3. When prompted during `./config.cmd`:
   - Accept default labels (`self-hosted,Windows,X64`)
   - **Install as a Windows Service** (`Yes`) using an account that has permission to write to `C:\inetpub\nahar-dms\` and manage IIS AppPools (e.g., `NT AUTHORITY\SYSTEM` or a local Administrator service account).

---

## Step 4: Configure GitHub Variables & Secrets

In **`Settings -> Secrets and variables -> Actions`**:

### Repository Variables (`Variables` tab)
| Variable | Example Value | Notes |
| :--- | :--- | :--- |
| `FRONTEND_DEPLOY_PATH` | `C:\inetpub\nahar-dms\frontend` | Defaults to `C:\inetpub\nahar-dms\frontend` if unset |
| `API_DEPLOY_PATH` | `C:\inetpub\nahar-dms\api` | Defaults to `C:\inetpub\nahar-dms\api` if unset |
| `IIS_FRONTEND_APPPOOL` | `NaharFrontendPool` | Optional; stops/starts AppPool around sync |
| `IIS_API_APPPOOL` | `NaharApiPool` | Strongly recommended so `MC.DMS.Api.exe`/DLLs aren't locked |
| `FRONTEND_API_URL` | `https://api.nahargroup.co.in` | Optional; overrides `apiUrl` in `environment.prod.ts` during CI build (use `""` if proxied under same domain `/api`) |
| `OCR_DEPLOY_PATH` | `C:\nahar-dms\ocr-service` | Used when `deploy_ocr` is enabled via manual workflow dispatch |
| `OCR_SERVICE_NAME` | `NaharOcrService` | Windows/NSSM service name for Python OCR |

### Repository Secrets (`Secrets` tab)
| Secret | Value |
| :--- | :--- |
| `APPSETTINGS_PRODUCTION_JSON` | *(Optional)* Full JSON contents of `appsettings.Production.json` if you want CI/CD to manage it |

---

## Step 5: Deploy!

- Every `git push origin main` automatically builds Angular + .NET 10 and deploys to your RDP server.
- You can also trigger manual deploys (including syncing `ocr-service`) from the **Actions -> Build & Deploy Nahar Developers DMS -> Run workflow** button on GitHub.
