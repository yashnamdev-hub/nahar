<#
.SYNOPSIS
    Generates a SQL script to fix page counts in mc_ludhiyana_db without deploying any code.
.EXAMPLE
    .\scripts\Generate-PageCountUpdates.ps1 -Folder "C:\Users\Saiyam\Downloads\ScannedPDFs"
#>
param(
    [Parameter(Mandatory=$true)]
    [string]$Folder,
    [string]$OutputFile = "Fix_Page_Counts.sql"
)

if (-not (Test-Path $Folder)) {
    Write-Error "Folder not found: $Folder"
    exit 1
}

$pdfFiles = Get-ChildItem -Path $Folder -Filter "*.pdf" -Recurse
Write-Host "Found $($pdfFiles.Count) PDF files in $Folder. Calculating page counts..." -ForegroundColor Cyan

$sqlLines = [System.Collections.Generic.List[string]]::new()
$sqlLines.Add("-- ============================================================")
$sqlLines.Add("-- Retroactive Page Count Fix for mc_ludhiyana_db")
$sqlLines.Add("-- Generated automatically by scanning physical PDF files")
$sqlLines.Add("-- Zero deployment required: Run directly in SSMS")
$sqlLines.Add("-- ============================================================")
$sqlLines.Add("USE [mc_ludhiyana_db];")
$sqlLines.Add("GO`n")
$sqlLines.Add("BEGIN TRANSACTION;")
$sqlLines.Add("BEGIN TRY")

$processed = 0
$errors = 0

foreach ($file in $pdfFiles) {
    try {
        $pageCount = 1
        # Read trailer or regex for /Type /Page
        $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
        $text = [System.Text.Encoding]::ASCII.GetString($bytes)
        $matches = [regex]::Matches($text, "/Type\s*/Page\b")
        if ($matches.Count -gt 0) {
            $pageCount = $matches.Count
        } else {
            # Try /Count N match in /Pages dictionary
            $countMatch = [regex]::Match($text, "/Type\s*/Pages[\s\S]*?/Count\s+(\d+)")
            if (-not $countMatch.Success) {
                $countMatch = [regex]::Match($text, "/Count\s+(\d+)")
            }
            if ($countMatch.Success) {
                $pageCount = [int]$countMatch.Groups[1].Value
            }
        }

        if ($pageCount -lt 1) { $pageCount = 1 }

        $safeName = $file.Name.Replace("'", "''")
        $stmt = "    UPDATE [dms].[Documents] SET iExpectedPageCount = $pageCount, iScannedPageCount = $pageCount, iTotalPages = $pageCount, iProcessedPages = $pageCount WHERE sFilename = '$safeName' AND (iTotalPages = 1 OR iTotalPages IS NULL);"
        $sqlLines.Add($stmt)
        $processed++
        Write-Host "[$processed/$($pdfFiles.Count)] $($file.Name): $pageCount pages" -ForegroundColor Gray
    } catch {
        Write-Warning "Failed reading $($file.Name): $($_.Exception.Message)"
        $errors++
    }
}

$sqlLines.Add("`n    COMMIT TRANSACTION;")
$sqlLines.Add("    PRINT 'SUCCESS: All page counts updated successfully.';")
$sqlLines.Add("END TRY")
$sqlLines.Add("BEGIN CATCH")
$sqlLines.Add("    ROLLBACK TRANSACTION;")
$sqlLines.Add("    PRINT 'ERROR: ' + ERROR_MESSAGE();")
$sqlLines.Add("END CATCH;")
$sqlLines.Add("GO")

[System.IO.File]::WriteAllLines((Join-Path (Get-Location) $OutputFile), $sqlLines)
Write-Host "`nSUCCESS! Processed $processed PDFs ($errors errors)." -ForegroundColor Green
Write-Host "SQL Script generated at: $((Get-Item $OutputFile).FullName)" -ForegroundColor Yellow
Write-Host "Open this file in SSMS and press F5 to update database directly without deployment." -ForegroundColor Green
