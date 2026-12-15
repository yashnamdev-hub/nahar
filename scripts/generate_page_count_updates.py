# ==============================================================================
# Script: generate_page_count_updates.py
# Usage: python generate_page_count_updates.py "C:\Path\To\Your\PDF_Folder"
# ==============================================================================
import os
import sys
import fitz  # PyMuPDF

def generate_sql(folder_path, output_sql="Fix_Page_Counts.sql"):
    if not os.path.exists(folder_path):
        print(f"Error: Folder does not exist: {folder_path}")
        return

    sql_statements = []
    sql_statements.append("-- ============================================================")
    sql_statements.append("-- Retroactive Page Count Fix for mc_ludhiyana_db")
    sql_statements.append("-- Generated automatically by scanning physical PDF files")
    sql_statements.append("-- ============================================================")
    sql_statements.append("USE [mc_ludhiyana_db];")
    sql_statements.append("GO\n")
    sql_statements.append("BEGIN TRANSACTION;")
    sql_statements.append("BEGIN TRY")

    processed = 0
    errors = 0

    for root, _, files in os.walk(folder_path):
        for f in files:
            if f.lower().endswith(".pdf"):
                full_path = os.path.join(root, f)
                try:
                    doc = fitz.open(full_path)
                    pages = doc.page_count
                    doc.close()
                    # Escaping single quotes in filename
                    safe_name = f.replace("'", "''")
                    stmt = (
                        f"    UPDATE [dms].[Documents] "
                        f"SET iExpectedPageCount = {pages}, iScannedPageCount = {pages}, "
                        f"iTotalPages = {pages}, iProcessedPages = {pages} "
                        f"WHERE sFilename = '{safe_name}' AND (iTotalPages = 1 OR iTotalPages IS NULL);"
                    )
                    sql_statements.append(stmt)
                    processed += 1
                except Exception as ex:
                    print(f"Failed to read {f}: {ex}")
                    errors += 1

    sql_statements.append("\n    COMMIT TRANSACTION;")
    sql_statements.append("    PRINT 'SUCCESS: All page counts updated successfully.';")
    sql_statements.append("END TRY")
    sql_statements.append("BEGIN CATCH")
    sql_statements.append("    ROLLBACK TRANSACTION;")
    sql_statements.append("    PRINT 'ERROR: ' + ERROR_MESSAGE();")
    sql_statements.append("END CATCH;")
    sql_statements.append("GO")

    with open(output_sql, "w", encoding="utf-8") as out:
        out.write("\n".join(sql_statements))

    print(f"\nCompleted! Processed {processed} PDFs ({errors} errors).")
    print(f"Generated SQL script: {os.path.abspath(output_sql)}")

if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("Usage: python generate_page_count_updates.py <FOLDER_PATH_CONTAINING_PDFS>")
    else:
        generate_sql(sys.argv[1])
