# CI/CD Deployment Guide — Nahar Developers DMS (GitHub Actions -> Windows RDP Server)

This repository is configured with a two-stage GitHub Actions pipeline in `.github/workflows/deploy.yml`:
1. **`build` job (`windows-latest`)**: Compiles the Angular production bundle (`dist/mc-dms-frontend/browser`) and publishes the self-contained `.NET 10` API (`win-x64`) on GitHub's cloud runner.
2. **`deploy` job (`[self-hosted, windows]`)**: Runs on your `nahar-server` self-hosted runner on the Windows RDP server, safely syncs files to `C:\inetpub\wwwroot\nahar\frontend` and `C:\inetpub\wwwroot\nahar\api` via `scripts/deploy/deploy-rdp.ps1` (using `app_offline.htm` so `NETWORK SERVICE` can safely unlock and replace `.NET` DLLs without needing IIS admin privileges), and preserves `Uploads/`, `logs/`, and `appsettings.Production.json`.

---

## Step 1: IIS Setup on Your Windows RDP Server

1. **Install Prerequisites** (skip any already installed):
   - **IIS** with **URL Rewrite Module 2.1** (required by `src/mc-dms-frontend/public/web.config` for Angular routes)
   - **.NET 10 Hosting Bundle** (provides `AspNetCoreModuleV2` in IIS for `src/MC.DMS.Api/web.config`)
   - **Tesseract OCR** (`C:\Program Files\Tesseract-OCR`) + Python 3.10+ & **NSSM** (if running `ocr-service` on port `8500`)
2. **Create Two Separate IIS Sites** (do **not** point both Frontend and API to the same folder, as both have a root `web.config`):
   - **Frontend IIS Site** -> Physical Path: **`C:\inetpub\wwwroot\nahar\frontend`**
     - Dedicated AppPool: **No Managed Code** (e.g., `NaharFrontendPool`)
     - Binding: e.g. port `80` (or your domain `https://nahardms.yourdomain.com`)
   - **API IIS Site** -> Physical Path: **`C:\inetpub\wwwroot\nahar\api`**
     - Dedicated AppPool: **No Managed Code** (e.g., `NaharApiPool`)
     - Binding: e.g. port `5001` (or your API domain `https://api-nahardms.yourdomain.com`)
   - *(Note: API controllers use `[Route("api/v1/[controller]")]`, so avoid mounting the API as an `/api` virtual sub-app unless you configure an IIS URL Rewrite reverse proxy.)*
3. **Folder Permissions**:
   - Because `NETWORK SERVICE` is already allowed on `C:\inetpub\wwwroot\nahar`, sub-folders `frontend` and `api` inherit permissions automatically.
   - Ensure the API AppPool identity (`IIS AppPool\NaharApiPool` or `NETWORK SERVICE`) has **Modify** permissions on `C:\inetpub\wwwroot\nahar\api\Uploads` and `C:\inetpub\wwwroot\nahar\api\logs`.

---

## Step 2: Configure Your Production Database & `appsettings.Production.json`

1. Copy `src/MC.DMS.Api/appsettings.Production.json.example` to:
   **`C:\inetpub\wwwroot\nahar\api\appsettings.Production.json`** on the RDP server.
2. The connection strings are pre-filled for your RDP SQL instance **`localhost\SQLEXPRESS`** and database **`Nahar-DMS`**:
   - If using **Windows Authentication (`Trusted_Connection=True`)**, grant your IIS AppPool identity access in SSMS on `localhost\SQLEXPRESS`:
     ```sql
     USE [Nahar-DMS];
     CREATE LOGIN [IIS APPPOOL\NaharApiPool] FROM WINDOWS;
     CREATE USER [IIS APPPOOL\NaharApiPool] FOR LOGIN [IIS APPPOOL\NaharApiPool];
     ALTER ROLE [db_owner] ADD MEMBER [IIS APPPOOL\NaharApiPool];
     ```
     *(If your IIS AppPool runs under `NetworkService`, grant `[NT AUTHORITY\NETWORK SERVICE]` instead.)*
   - If using **SQL Server Authentication**, replace `Trusted_Connection=True;` with `User Id=YOUR_SQL_USER;Password=YOUR_SQL_PASSWORD;`.
3. Also set in `appsettings.Production.json`:
   - `Cors:AllowedOrigins` -> your exact Frontend URL (e.g., `http://156.238.99.122` or `http://156.238.99.122:8080`)
   - `Jwt:Secret` -> strong random 32+ char key
   - `Encryption:Keys:key-v1` -> 32-byte Base64 AES key
   - `RabbitMQ:Enabled` -> set to `false` if RabbitMQ is not installed on the server
4. `deploy-rdp.ps1` **preserves `appsettings.Production.json`** across every deployment (unless you intentionally store it in the optional `APPSETTINGS_PRODUCTION_JSON` GitHub Secret).

---

## Step 3: Set GitHub Variables & Run Deployment

In **`https://github.com/yashnamdev-hub/nahar/settings/variables/actions`**:

| Variable | Value | Notes |
| :--- | :--- | :--- |
| `FRONTEND_API_URL` | `http://156.238.99.122:5001` | Set to your live API URL (or `SAME_ORIGIN` if behind a reverse proxy). **Required so Angular doesn't call the old demo API URL.** |
| `FRONTEND_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\frontend` | Optional (already the default) |
| `API_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\api` | Optional (already the default) |
| `OCR_DEPLOY_PATH` | `C:\inetpub\wwwroot\nahar\ocr-service` | Optional (already the default) |
| `IIS_FRONTEND_APPPOOL` | `NaharFrontendPool` | Optional; if `NETWORK SERVICE` lacks IIS admin rights, script warns safely and proceeds |
| `IIS_API_APPPOOL` | `NaharApiPool` | Optional; `app_offline.htm` still unlocks API files automatically |
| `OCR_SERVICE_NAME` | `NaharOcrService` | Used when `deploy_ocr` is enabled via manual workflow dispatch |

Once `FRONTEND_API_URL` is set, trigger a fresh run from **Actions -> Build & Deploy Nahar Developers DMS -> Run workflow** (or push a commit to `main`).
