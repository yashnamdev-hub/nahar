# CI/CD Deployment Guide — Nahar Developers DMS (GitHub Actions -> Windows RDP Server)

This repository is configured with a two-stage GitHub Actions pipeline in `.github/workflows/deploy.yml`:
1. **`build` job (`windows-latest`)**: Compiles the Angular production bundle (`dist/mc-dms-frontend/browser`) and publishes the self-contained `.NET 10` API (`win-x64`) on GitHub's cloud runner.
2. **`deploy` job (`[self-hosted, windows]`)**: Runs on your `nahar-server` self-hosted runner on the Windows RDP server, safely syncs files to `C:\inetpub\wwwroot\nahar\frontend` and `C:\inetpub\wwwroot\nahar\api` via `scripts/deploy/deploy-rdp.ps1` (using `app_offline.htm` so `NETWORK SERVICE` can unlock and replace `.NET` DLLs without needing IIS admin privileges), and preserves `Uploads/` and `logs/`.

---

## Configuration Model (Single `appsettings.json`)

- `src/MC.DMS.Api/appsettings.json` is the **only** configuration file used across local, staging, and production.
- Database connection is configured for **`156.238.99.122`** / **`Nahar-DMS`** (`nahar_app`).
- **Important**: Keep `https://github.com/yashnamdev-hub/nahar` **Private** on GitHub because credentials live in `appsettings.json`.

---

## Step 1: IIS Setup on Your Windows RDP Server

1. **Install Prerequisites** (skip any already installed):
   - **IIS** with **URL Rewrite Module 2.1** (required by `src/mc-dms-frontend/public/web.config` for Angular routes)
   - **.NET 10 Hosting Bundle** (provides `AspNetCoreModuleV2` in IIS for `src/MC.DMS.Api/web.config`)
   - **Tesseract OCR** (`C:\Program Files\Tesseract-OCR`) + Python 3.10+ & **NSSM** (if running `ocr-service` on port `8500`)
2. **Create Two Separate IIS Sites** (do **not** point both Frontend and API to the same folder, as both have a root `web.config`, and API controllers route at `api/v1/[controller]`):
   - **Frontend IIS Site** -> Physical Path: **`C:\inetpub\wwwroot\nahar\frontend`**
     - Dedicated AppPool: **No Managed Code** (e.g., `NaharFrontendPool`)
     - Binding: `http`, Port `80` (or `8080`)
   - **API IIS Site** -> Physical Path: **`C:\inetpub\wwwroot\nahar\api`**
     - Dedicated AppPool: **No Managed Code** (e.g., `NaharApiPool`)
     - Binding: `http`, Port `5001`
3. **Firewall & Permissions**:
   - Open inbound TCP ports `80` (or `8080`) and `5001` in Windows Firewall and any cloud/VPS firewall.
   - Ensure the API AppPool identity (`IIS AppPool\NaharApiPool` or `NETWORK SERVICE`) has **Modify** permissions on `C:\inetpub\wwwroot\nahar\api\Uploads` and `C:\inetpub\wwwroot\nahar\api\logs`.

---

## Step 2: Set GitHub Variables & Deploy

In **`https://github.com/yashnamdev-hub/nahar/settings/variables/actions`**:

| Variable | Value | Notes |
| :--- | :--- | :--- |
| `FRONTEND_API_URL` | `http://156.238.99.122:5001` | Set to your live API URL (or `SAME_ORIGIN` if behind a reverse proxy). **Required so Angular doesn't call the old demo API URL.** |
| `FRONTEND_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\frontend` | Optional (already the default) |
| `API_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\api` | Optional (already the default) |
| `OCR_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\ocr-service` | Optional (already the default) |
| `IIS_FRONTEND_APPPOOL` | `NaharFrontendPool` | Optional |
| `IIS_API_APPPOOL` | `NaharApiPool` | Optional; `app_offline.htm` still unlocks API files automatically |
| `OCR_SERVICE_NAME` | `NaharOcrService` | Used when `deploy_ocr` is enabled via manual workflow dispatch |

Once `FRONTEND_API_URL` is set, trigger a fresh run from **Actions -> Build & Deploy Nahar Developers DMS -> Run workflow** (or push a commit to `main`).
