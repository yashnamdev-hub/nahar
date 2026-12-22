using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Application.Services;

public sealed class DocumentIndexExcelService : IDocumentIndexExcelService
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IDocumentIndexRepository _documentIndexRepository;
    private readonly ILogger<DocumentIndexExcelService> _logger;

    public DocumentIndexExcelService(
        IDbConnectionFactory connectionFactory,
        IDocumentIndexRepository documentIndexRepository,
        ILogger<DocumentIndexExcelService> logger)
    {
        _connectionFactory = connectionFactory;
        _documentIndexRepository = documentIndexRepository;
        _logger = logger;
    }

    public async Task<byte[]> GenerateTemplateAsync(CancellationToken ct = default)
    {
        var masters = await LoadMasterLookupsAsync(ct);

        using var workbook = new XLWorkbook();

        // ═══════════════════════════════════════════════════════════════════════
        // Sheet 1: Data Entry Template
        // ═══════════════════════════════════════════════════════════════════════
        var ws = workbook.Worksheets.Add("Document Index Intake");
        ws.ShowGridLines = true;

        var headers = new[]
        {
            "Company Name *",
            "Location *",
            "Department Name *",
            "Category Name *",
            "Sub-Category Name *",
            "File Number *",
            "File Title / Name",
            "Document Year",
            "Physical Received Date (DD-MM-YYYY) *"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138); // Deep Navy
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(15, 23, 42);
        }
        ws.Row(1).Height = 28;

        // Add Field Guidance Comments on Headers
        ws.Cell(1, 1).CreateComment().AddText("Mandatory. Enter exact Company Name (e.g. Nahar Builders Ltd). See 'Master Reference' sheet.");
        ws.Cell(1, 2).CreateComment().AddText("Mandatory. Enter exact Location (e.g. Chandivali). See 'Master Reference' sheet.");
        ws.Cell(1, 3).CreateComment().AddText("Mandatory. Enter exact Department Name (e.g. Legal). See 'Master Reference' sheet.");
        ws.Cell(1, 4).CreateComment().AddText("Mandatory. Enter exact Category Name belonging to the department (e.g. Layout). See 'Master Reference' sheet.");
        ws.Cell(1, 5).CreateComment().AddText("Mandatory. Enter exact Sub-Category Name belonging to the category (e.g. Title Document). See 'Master Reference' sheet.");
        ws.Cell(1, 6).CreateComment().AddText("Mandatory. Unique physical file identifier. E.g. NHR/LEG/2026/001");
        ws.Cell(1, 7).CreateComment().AddText("Optional. Title, subject, or description of file.");
        ws.Cell(1, 8).CreateComment().AddText($"Optional. 4-digit document year (1900 to {DateTimeOffset.UtcNow.Year}). Defaults to current year if blank.");
        ws.Cell(1, 9).CreateComment().AddText("Mandatory. Date physical document was received. Format DD-MM-YYYY (e.g. 22-12-2026). Cannot be a future date.");

        // Add 2 Sample Demonstration Rows
        var sampleCompany = masters.Zones.FirstOrDefault()?.Name ?? "Nahar Builders Ltd";
        var sampleLocation = NormalizeWardDisplay(masters.Wards.FirstOrDefault()?.Name) ?? "Chandivali";
        var sampleDept = masters.Departments.FirstOrDefault()?.Name ?? "Legal";
        var sampleDeptId = masters.Departments.FirstOrDefault()?.Id ?? 1;
        var sampleCatObj = masters.Categories.FirstOrDefault(c => c.DepartmentId == sampleDeptId)
                           ?? masters.Categories.FirstOrDefault();
        var sampleCat = sampleCatObj?.Name ?? "Layout";
        var sampleCatId = sampleCatObj?.Id ?? 0;
        var sampleSubCat = masters.SubCategories.FirstOrDefault(sc => sc.CategoryId == sampleCatId)?.Name
                           ?? masters.SubCategories.FirstOrDefault()?.Name ?? "Title Document";

        var todayStr = DateTimeOffset.UtcNow.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

        var sampleRows = new[]
        {
            new object[] { sampleCompany, sampleLocation, sampleDept, sampleCat, sampleSubCat, "NHR/LEG/2026/001", "Title Deed & Property Clearance", DateTimeOffset.UtcNow.Year, todayStr },
            new object[] { sampleCompany, sampleLocation, sampleDept, sampleCat, sampleSubCat, "NHR/LEG/2026/002", "", "", todayStr }
        };

        for (int r = 0; r < sampleRows.Length; r++)
        {
            int rowIdx = r + 2;
            for (int c = 0; c < sampleRows[r].Length; c++)
            {
                var cell = ws.Cell(rowIdx, c + 1);
                cell.Value = sampleRows[r][c]?.ToString() ?? string.Empty;
                cell.Style.Font.FontColor = XLColor.FromArgb(71, 85, 105);
                cell.Style.Fill.BackgroundColor = XLColor.FromArgb(248, 250, 252);
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
                cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(203, 213, 225);
            }
        }

        ws.Columns(1, headers.Length).AdjustToContents(15.0, 50.0);

        // ═══════════════════════════════════════════════════════════════════════
        // Sheet 2: Master Reference Lookup Guide
        // ═══════════════════════════════════════════════════════════════════════
        var refWs = workbook.Worksheets.Add("Master Reference (Lookups)");
        refWs.ShowGridLines = true;

        var refHeaders = new[]
        {
            "Available Companies",
            "Available Locations",
            "Available Departments",
            "Available Categories (Department)",
            "Available Sub-Categories (Category)"
        };

        for (int i = 0; i < refHeaders.Length; i++)
        {
            var cell = refWs.Cell(1, i + 1);
            cell.Value = refHeaders[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(37, 99, 235); // Royal Blue
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(30, 58, 138);
        }
        refWs.Row(1).Height = 26;

        // Populate Zone column
        for (int i = 0; i < masters.Zones.Count; i++)
        {
            var cell = refWs.Cell(i + 2, 1);
            cell.Value = masters.Zones[i].Name;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        // Populate Location column (independent of Company)
        for (int i = 0; i < masters.Wards.Count; i++)
        {
            var cell = refWs.Cell(i + 2, 2);
            var w = masters.Wards[i];
            cell.Value = NormalizeWardDisplay(w.Name) ?? w.Name;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        // Populate Department column
        for (int i = 0; i < masters.Departments.Count; i++)
        {
            var cell = refWs.Cell(i + 2, 3);
            cell.Value = masters.Departments[i].Name;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        // Populate Category column
        for (int i = 0; i < masters.Categories.Count; i++)
        {
            var cell = refWs.Cell(i + 2, 4);
            var cat = masters.Categories[i];
            var dName = masters.Departments.FirstOrDefault(d => d.Id == cat.DepartmentId)?.Name;
            cell.Value = string.IsNullOrWhiteSpace(dName) ? cat.Name : $"{cat.Name} ({dName})";
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        // Populate Sub-Category column
        for (int i = 0; i < masters.SubCategories.Count; i++)
        {
            var cell = refWs.Cell(i + 2, 5);
            var sc = masters.SubCategories[i];
            var cName = masters.Categories.FirstOrDefault(c => c.Id == sc.CategoryId)?.Name;
            cell.Value = string.IsNullOrWhiteSpace(cName) ? sc.Name : $"{sc.Name} ({cName})";
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        refWs.Columns(1, refHeaders.Length).AdjustToContents(18.0, 55.0);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<DocumentIndexBulkImportResult> ImportExcelAsync(
        Stream stream,
        int createdByUserId,
        CancellationToken ct = default)
    {
        var masters = await LoadMasterLookupsAsync(ct);
        var existingFileNumbers = await LoadExistingFileNumbersAsync(ct);

        using var workbook = new XLWorkbook(stream);
        var ws = workbook.Worksheets.FirstOrDefault(w => w.Name.Contains("Intake", StringComparison.OrdinalIgnoreCase))
                 ?? workbook.Worksheets.FirstOrDefault();

        if (ws is null)
        {
            return new DocumentIndexBulkImportResult(
                TotalRows: 0,
                SuccessCount: 0,
                FailureCount: 1,
                SkippedCount: 0,
                Errors: new List<DocumentIndexBulkImportRowError>
                {
                    new(1, string.Empty, "No valid worksheet found in the uploaded Excel workbook.")
                },
                ImportedRecords: new List<DocumentIndexResult>()
            );
        }

        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
        if (lastRow < 2)
        {
            return new DocumentIndexBulkImportResult(
                TotalRows: 0,
                SuccessCount: 0,
                FailureCount: 1,
                SkippedCount: 0,
                Errors: new List<DocumentIndexBulkImportRowError>
                {
                    new(1, string.Empty, "The uploaded Excel sheet contains no data rows to import.")
                },
                ImportedRecords: new List<DocumentIndexResult>()
            );
        }

        // Detect intake columns dynamically and locate or create single 'Status' column (Requirement A1)
        int fileNumCol = -1;
        int fileNameCol = -1;
        int zoneCol = -1;
        int blockCol = -1;
        int deptCol = -1;
        int catCol = -1;
        int subCatCol = -1;
        int yearCol = -1;
        int recDateCol = -1;
        int retDateCol = -1;
        int scanByCol = -1;
        int scanDateCol = -1;
        int statusCol = -1;

        var firstRow = ws.Row(1);
        int lastColUsed = ws.LastColumnUsed()?.ColumnNumber() ?? 9;
        for (int col = 1; col <= lastColUsed; col++)
        {
            var h = firstRow.Cell(col).GetString().Trim();
            var hl = h.ToLowerInvariant();
            if (statusCol == -1 && (hl.Equals("status") || hl.Equals("upload status") || hl.Equals("import status")))
            {
                statusCol = col;
            }
            else if (fileNumCol == -1 && (hl.Contains("file number") || hl.Contains("file #") || hl.Contains("fileno")))
            {
                fileNumCol = col;
            }
            else if (fileNameCol == -1 && (hl.Contains("file title") || hl.Contains("file name") || hl.Contains("subject")))
            {
                fileNameCol = col;
            }
            else if (zoneCol == -1 && (hl.Contains("company") || hl.Contains("zone")))
            {
                zoneCol = col;
            }
            else if (blockCol == -1 && (hl.Contains("location") || hl.Contains("block") || hl.Contains("ward")))
            {
                blockCol = col;
            }
            else if (deptCol == -1 && hl.Contains("department"))
            {
                deptCol = col;
            }
            else if (subCatCol == -1 && (hl.Contains("sub-category") || hl.Contains("subcategory") || hl.Contains("sub category")))
            {
                subCatCol = col;
            }
            else if (catCol == -1 && hl.Contains("category"))
            {
                catCol = col;
            }
            else if (yearCol == -1 && hl.Contains("year"))
            {
                yearCol = col;
            }
            else if (recDateCol == -1 && hl.Contains("received date"))
            {
                recDateCol = col;
            }
            else if (retDateCol == -1 && hl.Contains("return date"))
            {
                retDateCol = col;
            }
            else if (scanByCol == -1 && (hl.Contains("scan by") || hl.Contains("scanned by")))
            {
                scanByCol = col;
            }
            else if (scanDateCol == -1 && (hl.Contains("scan date") || hl.Contains("scanned date")))
            {
                scanDateCol = col;
            }
        }

        if (zoneCol == -1) zoneCol = 1;
        if (blockCol == -1) blockCol = 2;
        if (deptCol == -1) deptCol = 3;
        if (catCol == -1) catCol = 4;
        if (subCatCol == -1) subCatCol = 5;
        if (fileNumCol == -1) fileNumCol = 6;
        if (fileNameCol == -1) fileNameCol = 7;
        if (yearCol == -1) yearCol = 8;
        if (recDateCol == -1) recDateCol = 9;

        if (statusCol == -1)
        {
            statusCol = lastColUsed + 1;
            var cell = ws.Cell(1, statusCol);
            cell.Value = "Status";
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138); // Deep Navy
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(15, 23, 42);
        }

        // Prepare lookup dictionaries for case-insensitive and whitespace-tolerant matching
        var zoneDict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var z in masters.Zones)
        {
            var raw = z.Name.Trim();
            var norm = NormalizeLookup(z.Name);
            var clean = raw.Replace(" ", "");
            zoneDict[raw] = z.Id;
            zoneDict[norm] = z.Id;
            zoneDict[clean] = z.Id;
            if (raw.StartsWith("Zone ", StringComparison.OrdinalIgnoreCase))
            {
                var letter = raw[5..].Trim();
                zoneDict[letter] = z.Id;
            }
        }

        var deptDict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in masters.Departments)
        {
            var raw = d.Name.Trim();
            var norm = NormalizeLookup(d.Name);
            deptDict[raw] = d.Id;
            deptDict[norm] = d.Id;
            deptDict[raw.Replace(" ", "")] = d.Id;
        }

        // Categories: (deptId, name) -> catId, and name -> (catId, deptId)
        var catByDept = new Dictionary<(int DeptId, string Name), int>();
        var catByName = new Dictionary<string, List<(int CatId, int? DeptId)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in masters.Categories)
        {
            var raw = c.Name.Trim();
            var norm = NormalizeLookup(c.Name);
            if (c.DepartmentId.HasValue)
            {
                catByDept[(c.DepartmentId.Value, raw.ToLowerInvariant())] = c.Id;
                catByDept[(c.DepartmentId.Value, norm.ToLowerInvariant())] = c.Id;
            }

            if (!catByName.TryGetValue(raw, out var list))
            {
                list = new List<(int, int?)>();
                catByName[raw] = list;
            }
            list.Add((c.Id, c.DepartmentId));

            if (!catByName.ContainsKey(norm))
            {
                catByName[norm] = list;
            }
        }

        // Sub-Categories: (catId, name) -> subCatId, and name -> (subCatId, catId)
        var subCatByCat = new Dictionary<(int CatId, string Name), int>();
        var subCatByName = new Dictionary<string, List<(int SubCatId, int CatId)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sc in masters.SubCategories)
        {
            var raw = sc.Name.Trim();
            var norm = NormalizeLookup(sc.Name);
            subCatByCat[(sc.CategoryId, raw.ToLowerInvariant())] = sc.Id;
            subCatByCat[(sc.CategoryId, norm.ToLowerInvariant())] = sc.Id;

            if (!subCatByName.TryGetValue(raw, out var scList))
            {
                scList = new List<(int, int)>();
                subCatByName[raw] = scList;
            }
            scList.Add((sc.Id, sc.CategoryId));

            if (!subCatByName.ContainsKey(norm))
            {
                subCatByName[norm] = scList;
            }
        }

        // Blocks (formerly Wards): match by full name, normalized name, or numeric block number (supports legacy 'Ward' & new 'Block')
        var wardByName = new Dictionary<string, WardLookupRecord>(StringComparer.OrdinalIgnoreCase);
        var wardByNumber = new Dictionary<int, WardLookupRecord>();
        foreach (var w in masters.Wards)
        {
            var raw = w.Name.Trim();
            var norm = NormalizeLookup(w.Name);
            wardByName[raw] = w;
            wardByName[norm] = w;
            wardByName[raw.Replace(" ", "")] = w;

            var blockVariant = NormalizeWardDisplay(raw) ?? raw;
            wardByName[blockVariant] = w;
            wardByName[NormalizeLookup(blockVariant)] = w;
            wardByName[blockVariant.Replace(" ", "")] = w;

            var wardVariant = Regex.Replace(raw, @"\bblock\b", "Ward", RegexOptions.IgnoreCase);
            wardByName[wardVariant] = w;
            wardByName[NormalizeLookup(wardVariant)] = w;
            wardByName[wardVariant.Replace(" ", "")] = w;

            if (w.WardNumber.HasValue)
            {
                var num = w.WardNumber.Value;
                wardByNumber[num] = w;
                wardByName[num.ToString()] = w;
                wardByName[$"Block {num}"] = w;
                wardByName[$"Block-{num}"] = w;
                wardByName[$"Block{num}"] = w;
                wardByName[$"Ward {num}"] = w;
                wardByName[$"Ward-{num}"] = w;
                wardByName[$"Ward{num}"] = w;
            }
        }

        var errors = new List<DocumentIndexBulkImportRowError>();
        var imported = new List<DocumentIndexResult>();
        var seenInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var currentYear = DateTimeOffset.UtcNow.Year;
        var today = DateTimeOffset.UtcNow.Date;

        int totalDataRows = 0;
        int skippedCount = 0;

        for (int rowNum = 2; rowNum <= lastRow; rowNum++)
        {
            var row = ws.Row(rowNum);

            // Extract row values dynamically by detected column indices
            string fileNum = fileNumCol > 0 ? GetCellString(row.Cell(fileNumCol)) : string.Empty;
            if (!string.IsNullOrWhiteSpace(fileNum))
            {
                // Auto-strip accidental extensions (e.g., .pdf, .docx, .tif, .tiff) to ensure clean indexing registry
                fileNum = System.Text.RegularExpressions.Regex.Replace(fileNum.Trim(), @"\.(pdf|docx|tiff|tif|jpg|png)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            string fileName = fileNameCol > 0 ? GetCellString(row.Cell(fileNameCol)) : string.Empty;
            string zoneStr = zoneCol > 0 ? GetCellString(row.Cell(zoneCol)) : string.Empty;
            string wardStr = blockCol > 0 ? GetCellString(row.Cell(blockCol)) : string.Empty;
            string deptStr = deptCol > 0 ? GetCellString(row.Cell(deptCol)) : string.Empty;
            string catStr = catCol > 0 ? GetCellString(row.Cell(catCol)) : string.Empty;
            string subCatStr = subCatCol > 0 ? GetCellString(row.Cell(subCatCol)) : string.Empty;
            string yearStr = yearCol > 0 ? GetCellString(row.Cell(yearCol)) : string.Empty;
            var recDateCell = recDateCol > 0 ? row.Cell(recDateCol) : null;
            var retDateCell = retDateCol > 0 ? row.Cell(retDateCol) : null;
            string existingStatus = GetCellString(row.Cell(statusCol));

            // If entire row is completely empty, skip it
            if (string.IsNullOrWhiteSpace(fileNum) &&
                string.IsNullOrWhiteSpace(fileName) &&
                string.IsNullOrWhiteSpace(zoneStr) &&
                string.IsNullOrWhiteSpace(wardStr) &&
                string.IsNullOrWhiteSpace(deptStr) &&
                string.IsNullOrWhiteSpace(catStr) &&
                string.IsNullOrWhiteSpace(subCatStr))
            {
                continue;
            }

            totalDataRows++;

            var statusCell = row.Cell(statusCol);

            // ── Requirement A1: If row was previously successful on re-upload, skip without error! ──
            if (existingStatus.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                existingStatus.StartsWith("SKIPPED", StringComparison.OrdinalIgnoreCase))
            {
                skippedCount++;
                statusCell.Value = "SUCCESS";
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(240, 253, 244);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(22, 101, 52);
                statusCell.Style.Font.Bold = true;
                continue;
            }

            // ── Requirement A3: If File Number already exists in DB, automatically SKIP instead of throwing error! ──
            if (!string.IsNullOrWhiteSpace(fileNum) && existingFileNumbers.Contains(fileNum))
            {
                skippedCount++;
                statusCell.Value = "SKIPPED (Already Exists)";
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(239, 246, 255);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(30, 64, 175);
                statusCell.Style.Font.Bold = true;
                seenInFile.Add(fileNum);
                continue;
            }

            var rowErrors = new List<string>();

            // 1. File Number Validation
            if (string.IsNullOrWhiteSpace(fileNum))
            {
                rowErrors.Add("File Number is required.");
            }
            else
            {
                if (fileNum.Length > 100)
                    rowErrors.Add("File Number cannot exceed 100 characters.");

                if (seenInFile.Contains(fileNum))
                {
                    rowErrors.Add($"Duplicate File Number '{fileNum}' found in this spreadsheet.");
                }
            }

            // 2. File Title Validation
            if (!string.IsNullOrWhiteSpace(fileName) && fileName.Length > 500)
            {
                rowErrors.Add("File Title / Name cannot exceed 500 characters.");
            }

            // 3. Company Name Validation
            int? zoneId = null;
            var normZone = NormalizeLookup(zoneStr);
            if (string.IsNullOrWhiteSpace(zoneStr))
            {
                rowErrors.Add("Company Name is required.");
            }
            else if (zoneDict.TryGetValue(zoneStr, out var zId) || zoneDict.TryGetValue(normZone, out zId))
            {
                zoneId = zId;
            }
            else
            {
                rowErrors.Add($"Company Name '{zoneStr}' was not recognized.");
            }

            // 4. Location Validation (independent of Company Name)
            int? wardId = null;
            var normWard = NormalizeLookup(wardStr);
            if (string.IsNullOrWhiteSpace(wardStr))
            {
                rowErrors.Add("Location is required.");
            }
            else
            {
                WardLookupRecord? matchedWard = null;
                if (wardByName.TryGetValue(wardStr, out var wNamed) || wardByName.TryGetValue(normWard, out wNamed))
                {
                    matchedWard = wNamed;
                }
                else if (int.TryParse(wardStr, out var wNum) && wardByNumber.TryGetValue(wNum, out var wNumbered))
                {
                    matchedWard = wNumbered;
                }

                if (matchedWard != null)
                {
                    wardId = matchedWard.Id;
                }
                else
                {
                    rowErrors.Add($"Location '{wardStr}' was not recognized.");
                }
            }

            // 5. Department Validation
            int? deptId = null;
            var normDept = NormalizeLookup(deptStr);
            if (string.IsNullOrWhiteSpace(deptStr))
            {
                rowErrors.Add("Department Name is required.");
            }
            else if (deptDict.TryGetValue(deptStr, out var dId) || deptDict.TryGetValue(normDept, out dId))
            {
                deptId = dId;
            }
            else
            {
                rowErrors.Add($"Department '{deptStr}' was not recognized.");
            }

            // 6. Category Validation (Mandatory)
            int? catId = null;
            if (string.IsNullOrWhiteSpace(catStr))
            {
                rowErrors.Add("Category Name is required.");
            }
            else
            {
                var normCat = NormalizeLookup(catStr);
                if (deptId.HasValue)
                {
                    if (catByDept.TryGetValue((deptId.Value, catStr.ToLowerInvariant()), out var cId) ||
                        catByDept.TryGetValue((deptId.Value, normCat.ToLowerInvariant()), out cId))
                    {
                        catId = cId;
                    }
                    else if (catByName.TryGetValue(catStr, out var otherCats) || catByName.TryGetValue(normCat, out otherCats))
                    {
                        var otherDeptIds = otherCats.Select(c => c.DeptId).Where(id => id.HasValue).Distinct();
                        var otherDepts = masters.Departments.Where(d => otherDeptIds.Contains(d.Id)).Select(d => d.Name);
                        rowErrors.Add($"Category '{catStr}' does not belong to '{deptStr}'. (Belongs to: {string.Join(", ", otherDepts)}).");
                    }
                    else
                    {
                        rowErrors.Add($"Category '{catStr}' was not recognized.");
                    }
                }
                else if (catByName.TryGetValue(catStr, out var anyCats) || catByName.TryGetValue(normCat, out anyCats))
                {
                    catId = anyCats.First().CatId;
                }
                else
                {
                    rowErrors.Add($"Category '{catStr}' was not recognized.");
                }
            }

            // 6b. Sub-Category Validation (Mandatory)
            int? subCatId = null;
            if (string.IsNullOrWhiteSpace(subCatStr))
            {
                rowErrors.Add("Sub-Category Name is required.");
            }
            else
            {
                var normSubCat = NormalizeLookup(subCatStr);
                if (catId.HasValue)
                {
                    if (subCatByCat.TryGetValue((catId.Value, subCatStr.ToLowerInvariant()), out var scId) ||
                        subCatByCat.TryGetValue((catId.Value, normSubCat.ToLowerInvariant()), out scId))
                    {
                        subCatId = scId;
                    }
                    else if (subCatByName.TryGetValue(subCatStr, out var otherSubCats) || subCatByName.TryGetValue(normSubCat, out otherSubCats))
                    {
                        var otherCatIds = otherSubCats.Select(sc => sc.CatId).Distinct();
                        var otherCatsNames = masters.Categories.Where(c => otherCatIds.Contains(c.Id)).Select(c => c.Name);
                        rowErrors.Add($"Sub-Category '{subCatStr}' does not belong to Category '{catStr}'. (Belongs to: {string.Join(", ", otherCatsNames)}).");
                    }
                    else
                    {
                        rowErrors.Add($"Sub-Category '{subCatStr}' was not recognized.");
                    }
                }
                else if (subCatByName.TryGetValue(subCatStr, out var anySubCats) || subCatByName.TryGetValue(normSubCat, out anySubCats))
                {
                    subCatId = anySubCats.First().SubCatId;
                }
                else
                {
                    rowErrors.Add($"Sub-Category '{subCatStr}' was not recognized.");
                }
            }

            // 7. Year Validation
            int? year = null;
            if (!string.IsNullOrWhiteSpace(yearStr))
            {
                if (int.TryParse(yearStr, out var parsedYear) && parsedYear >= 1900 && parsedYear <= currentYear)
                {
                    year = parsedYear;
                }
                else
                {
                    rowErrors.Add($"Document Year must be a valid 4-digit year between 1900 and {currentYear}.");
                }
            }
            else
            {
                year = currentYear;
            }

            // 8. Physical Received Date Validation
            DateTimeOffset? recDate = null;
            if (recDateCell != null && TryExtractDate(recDateCell, out var parsedRecDate))
            {
                if (parsedRecDate.Date > today)
                {
                    rowErrors.Add("Physical Received Date cannot be greater than calendar date (today).");
                }
                else
                {
                    recDate = parsedRecDate;
                }
            }
            else
            {
                rowErrors.Add("Physical Received Date is required and must be a valid date (e.g. DD-MM-YYYY or YYYY-MM-DD).");
            }

            // 9. Return Date Validation
            DateTimeOffset? retDate = null;
            if (retDateCell != null && !retDateCell.IsEmpty() && !string.IsNullOrWhiteSpace(GetCellString(retDateCell)))
            {
                if (TryExtractDate(retDateCell, out var parsedRetDate))
                {
                    if (parsedRetDate.Date < today.AddDays(-1))
                    {
                        rowErrors.Add("Expected / Actual Return Date cannot be less than calendar date (today).");
                    }
                    else
                    {
                        retDate = parsedRetDate;
                    }
                }
                else
                {
                    rowErrors.Add("Expected / Actual Return Date is not a valid date format (e.g. DD-MM-YYYY or YYYY-MM-DD).");
                }
            }

            // Record Errors or Insert
            if (rowErrors.Count > 0)
            {
                var errMsg = string.Join(" ", rowErrors);
                errors.Add(new DocumentIndexBulkImportRowError(
                    RowNumber: rowNum,
                    FileNumber: fileNum,
                    ErrorMessage: errMsg
                ));

                statusCell.Value = $"FAILED: {errMsg}";
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(254, 242, 242);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(153, 27, 27);
                statusCell.Style.Font.Bold = true;
            }
            else
            {
                try
                {
                    var cmd = new CreateDocumentIndexCommand(
                        FileNumber: fileNum.Trim(),
                        FileName: string.IsNullOrWhiteSpace(fileName) ? string.Empty : fileName.Trim(),
                        DepartmentId: deptId!.Value,
                        CategoryId: catId,
                        SubCategoryId: subCatId,
                        CreatedBy: createdByUserId,
                        Year: year,
                        ZoneId: zoneId,
                        WardId: wardId,
                        DocReceivedDate: recDate,
                        DocReturnDate: retDate
                    );

                    var res = await _documentIndexRepository.InsertAsync(cmd, ct);
                    imported.Add(res);
                    seenInFile.Add(fileNum);
                    existingFileNumbers.Add(fileNum);

                    statusCell.Value = "SUCCESS";
                    statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(240, 253, 244);
                    statusCell.Style.Font.FontColor = XLColor.FromArgb(22, 101, 52);
                    statusCell.Style.Font.Bold = true;
                }
                catch (Exception ex)
                {
                    if (ex.Message.Contains("already indexed") || ex.Message.Contains("already exists"))
                    {
                        skippedCount++;
                        statusCell.Value = "SKIPPED (Already Exists)";
                        statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(239, 246, 255);
                        statusCell.Style.Font.FontColor = XLColor.FromArgb(30, 64, 175);
                        statusCell.Style.Font.Bold = true;
                    }
                    else
                    {
                        var errMsg = $"Insertion failed: {ex.Message}";
                        errors.Add(new DocumentIndexBulkImportRowError(
                            RowNumber: rowNum,
                            FileNumber: fileNum,
                            ErrorMessage: errMsg
                        ));

                        statusCell.Value = $"FAILED: {errMsg}";
                        statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(254, 242, 242);
                        statusCell.Style.Font.FontColor = XLColor.FromArgb(153, 27, 27);
                        statusCell.Style.Font.Bold = true;
                    }
                }
            }
        }

        ws.Column(statusCol).AdjustToContents(15, 75);

        using var outMs = new MemoryStream();
        workbook.SaveAs(outMs);
        var updatedBytes = outMs.ToArray();
        var base64 = Convert.ToBase64String(updatedBytes);
        var updatedFileName = $"Document_Index_Status_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";

        return new DocumentIndexBulkImportResult(
            TotalRows: totalDataRows,
            SuccessCount: imported.Count,
            FailureCount: errors.Count,
            SkippedCount: skippedCount,
            Errors: errors,
            ImportedRecords: imported,
            UpdatedExcelBase64: base64,
            UpdatedExcelFileName: updatedFileName
        );
    }

    private static string NormalizeLookup(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var s = input.Trim();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*/\s*", " / ");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*&\s*", " & ");
        return s;
    }

    private static string? NormalizeWardDisplay(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;
        return Regex.Replace(input.Trim(), @"\bward\b", m => char.IsUpper(m.Value[0]) ? "Block" : "block", RegexOptions.IgnoreCase);
    }

    private static string GetCellString(IXLCell cell)
    {
        if (cell == null || cell.IsEmpty()) return string.Empty;
        return cell.Value.ToString()?.Trim() ?? string.Empty;
    }

    private static bool TryExtractDate(IXLCell cell, out DateTimeOffset date)
    {
        date = default;
        if (cell == null || cell.IsEmpty()) return false;

        // 1. Direct DateTime in Excel Cell
        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue<DateTime>(out var cellDt))
        {
            date = new DateTimeOffset(DateTime.SpecifyKind(cellDt.Date, DateTimeKind.Utc));
            return true;
        }

        // 2. Numeric Serial Date in Excel (e.g. 46316)
        if (cell.DataType == XLDataType.Number && cell.TryGetValue<double>(out var serialDate))
        {
            if (serialDate >= 1 && serialDate <= 2958465)
            {
                try
                {
                    var dt = DateTime.FromOADate(serialDate);
                    date = new DateTimeOffset(DateTime.SpecifyKind(dt.Date, DateTimeKind.Utc));
                    return true;
                }
                catch { }
            }
        }

        // 3. String date formats & numeric text serials
        var text = cell.Value.ToString()?.Trim();
        if (string.IsNullOrWhiteSpace(text)) return false;

        // If the text is an OADate number (e.g. "46316")
        if (double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var numSerial) &&
            numSerial >= 1 && numSerial <= 2958465)
        {
            try
            {
                var dt = DateTime.FromOADate(numSerial);
                date = new DateTimeOffset(DateTime.SpecifyKind(dt.Date, DateTimeKind.Utc));
                return true;
            }
            catch { }
        }

        string[] formats =
        {
            "yyyy-MM-dd", "yyyy/MM/dd", "dd-MM-yyyy", "dd/MM/yyyy",
            "d-M-yyyy", "d/M/yyyy", "yyyy-M-d", "yyyy/M/d",
            "MM-dd-yyyy", "MM/dd/yyyy", "M/d/yyyy", "d/M/yyyy",
            "M/d/yyyy h:mm:ss tt", "MM/dd/yyyy hh:mm:ss tt",
            "M/d/yyyy hh:mm:ss tt", "MM/dd/yyyy h:mm:ss tt",
            "dd-MMM-yyyy", "d-MMM-yyyy",
            "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ"
        };

        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exactDt))
        {
            date = new DateTimeOffset(DateTime.SpecifyKind(exactDt.Date, DateTimeKind.Utc));
            return true;
        }

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
        {
            date = new DateTimeOffset(DateTime.SpecifyKind(dto.Date, DateTimeKind.Utc));
            return true;
        }

        return false;
    }

    private async Task<MasterLookupData> LoadMasterLookupsAsync(CancellationToken ct)
    {
        await using var conn = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        var zones = new List<ZoneLookupRecord>();
        var wards = new List<WardLookupRecord>();
        var depts = new List<DeptLookupRecord>();
        var cats = new List<CatLookupRecord>();
        var subCats = new List<SubCatLookupRecord>();

        const string sql = @"
            SELECT iZoneId, sZoneName FROM [master].[Zone] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL ORDER BY sZoneName;
            SELECT iWardId, sWardName, iWardNumber, iZoneId FROM [master].[Ward] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL ORDER BY iWardNumber, sWardName;
            SELECT iDepartmentId, sDepartmentName FROM [master].[Department] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL ORDER BY sDepartmentName;
            SELECT iCategoryId, sCategoryName, iDepartmentId FROM [master].[Category] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL ORDER BY sCategoryName;
            SELECT iSubCategoryId, sSubCategoryName, iCategoryId FROM [master].[SubCategory] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL ORDER BY sSubCategoryName;
        ";

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 180;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        // Result 1: Zones
        while (await reader.ReadAsync(ct))
        {
            zones.Add(new ZoneLookupRecord(reader.GetInt32(0), reader.GetString(1).Trim()));
        }

        // Result 2: Blocks (stored in [master].[Ward])
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                int id = reader.GetInt32(0);
                string name = NormalizeWardDisplay(reader.GetString(1).Trim()) ?? string.Empty;
                int? num = reader.IsDBNull(2) ? null : reader.GetInt32(2);
                int? zId = reader.IsDBNull(3) ? null : reader.GetInt32(3);
                wards.Add(new WardLookupRecord(id, name, num, zId));
            }
        }

        // Result 3: Departments
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                depts.Add(new DeptLookupRecord(reader.GetInt32(0), reader.GetString(1).Trim()));
            }
        }

        // Result 4: Categories
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                int id = reader.GetInt32(0);
                string name = reader.GetString(1).Trim();
                int? dId = reader.IsDBNull(2) ? null : reader.GetInt32(2);
                cats.Add(new CatLookupRecord(id, name, dId));
            }
        }

        // Result 5: Sub-Categories
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                int id = reader.GetInt32(0);
                string name = reader.GetString(1).Trim();
                int cId = reader.GetInt32(2);
                subCats.Add(new SubCatLookupRecord(id, name, cId));
            }
        }

        return new MasterLookupData(zones, wards, depts, cats, subCats);
    }

    private async Task<HashSet<string>> LoadExistingFileNumbersAsync(CancellationToken ct)
    {
        await using var conn = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        const string sql = "SELECT sFileNumber FROM [dms].[DocumentIndex] WITH (NOLOCK) WHERE bIsActive = 1 OR bIsActive IS NULL";
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 180;
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct))
        {
            if (!reader.IsDBNull(0))
            {
                set.Add(reader.GetString(0).Trim());
            }
        }
        return set;
    }

    public async Task<byte[]> ExportRegistryExcelAsync(
        string? searchText = null,
        int? departmentId = null,
        int? categoryId = null,
        int? year = null,
        bool? pendingUploadOnly = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int? createdBy = null,
        int? wardId = null,
        bool simpleScannedByOnly = false,
        CancellationToken ct = default)
    {
        var (records, _) = await _documentIndexRepository.GetPagedAsync(
            page: 1,
            pageSize: 10000,
            searchText: searchText,
            departmentId: departmentId,
            categoryId: categoryId,
            year: year,
            pendingUploadOnly: pendingUploadOnly,
            fromDate: fromDate,
            toDate: toDate,
            createdBy: createdBy,
            wardId: wardId,
            ct: ct);

        using var workbook = new XLWorkbook();
        var sheetTitle = simpleScannedByOnly ? "Scanned By Report" : "Physical Intake & Scan Report";
        var ws = workbook.Worksheets.Add(sheetTitle);
        ws.ShowGridLines = true;

        var headers = simpleScannedByOnly
            ? new[]
            {
                "S.No",
                "File Number",
                "Scanned By",
                "Scan Date"
            }
            : new[]
            {
                "S.No",
                "File Number",
                "File Title / Name",
                "Year",
                "Company Name",
                "Location",
                "Department",
                "Category",
                "Sub-Category",
                "Received Date",
                "Return Date",
                "Return Status",
                "Received By"
            };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(15, 23, 42);
        }
        ws.Row(1).Height = 28;
        ws.SheetView.FreezeRows(1);

        for (int i = 0; i < records.Count; i++)
        {
            var rec = records[i];
            int rowIdx = i + 2;

            var scanByText = string.IsNullOrWhiteSpace(rec.ScanBy) ? "-" : rec.ScanBy;
            var scanDateText = rec.ScanDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-";

            if (simpleScannedByOnly)
            {
                ws.Cell(rowIdx, 1).Value = i + 1;
                ws.Cell(rowIdx, 2).Value = rec.FileNumber ?? string.Empty;
                ws.Cell(rowIdx, 3).Value = scanByText;
                ws.Cell(rowIdx, 4).Value = scanDateText;
            }
            else
            {
                var blockDisplay = NormalizeWardDisplay(rec.WardName)
                    ?? (rec.WardId.HasValue ? $"Block #{rec.WardId}" : "-");

                ws.Cell(rowIdx, 1).Value = i + 1;
                ws.Cell(rowIdx, 2).Value = rec.FileNumber ?? string.Empty;
                ws.Cell(rowIdx, 3).Value = rec.FileName ?? string.Empty;
                ws.Cell(rowIdx, 4).Value = rec.Year;
                ws.Cell(rowIdx, 5).Value = string.IsNullOrWhiteSpace(rec.ZoneName) ? "-" : rec.ZoneName;
                ws.Cell(rowIdx, 6).Value = blockDisplay;
                ws.Cell(rowIdx, 7).Value = string.IsNullOrWhiteSpace(rec.DepartmentName) ? "-" : rec.DepartmentName;
                ws.Cell(rowIdx, 8).Value = string.IsNullOrWhiteSpace(rec.CategoryName) ? "-" : rec.CategoryName;
                ws.Cell(rowIdx, 9).Value = string.IsNullOrWhiteSpace(rec.SubCategoryName) ? "-" : rec.SubCategoryName;
                ws.Cell(rowIdx, 10).Value = rec.DocReceivedDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
                ws.Cell(rowIdx, 11).Value = rec.DocReturnDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-";
                ws.Cell(rowIdx, 12).Value = rec.DocReturnDate.HasValue ? "Returned" : "Physical Registry";
                ws.Cell(rowIdx, 13).Value = string.IsNullOrWhiteSpace(rec.CreatedByName) ? "-" : rec.CreatedByName;
            }

            var rowRange = ws.Range(rowIdx, 1, rowIdx, headers.Length);
            if (i % 2 == 1)
            {
                rowRange.Style.Fill.BackgroundColor = XLColor.FromArgb(248, 250, 252);
            }
            rowRange.Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
            rowRange.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
            rowRange.Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
            rowRange.Style.Border.InsideBorderColor = XLColor.FromArgb(226, 232, 240);
        }

        ws.Columns(1, headers.Length).AdjustToContents(12.0, 48.0);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<IReadOnlyList<BulkManifestItemDto>> ParseUploadManifestAsync(Stream stream, CancellationToken ct = default)
    {
        var rawFileNumbers = new List<string>();
        var rowMetadata = new Dictionary<string, (string? Title, int? Year, string? Status)>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var workbook = new XLWorkbook(stream);
            var ws = workbook.Worksheets.FirstOrDefault();
            if (ws == null) return Array.Empty<BulkManifestItemDto>();

            var firstRow = ws.FirstRowUsed();
            if (firstRow == null) return Array.Empty<BulkManifestItemDto>();

            int fileNumCol = -1;
            int titleCol = -1;
            int yearCol = -1;
            int statusCol = -1;

            int lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 10;
            for (int col = 1; col <= lastCol; col++)
            {
                var val = firstRow.Cell(col).GetString().Trim().ToLowerInvariant();
                if (fileNumCol == -1 && (val.Contains("file") || val.Contains("index") || val.Contains("number") || val.Contains("fileno")))
                {
                    fileNumCol = col;
                }
                else if (titleCol == -1 && (val.Contains("title") || val.Contains("name") || val.Contains("subject")))
                {
                    titleCol = col;
                }
                else if (yearCol == -1 && val.Contains("year"))
                {
                    yearCol = col;
                }
                else if (statusCol == -1 && (val.Equals("status") || val.Contains("upload status") || val.Contains("import status")))
                {
                    statusCol = col;
                }
            }

            if (fileNumCol == -1) fileNumCol = 1;

            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
            for (int row = firstRow.RowNumber() + 1; row <= lastRow; row++)
            {
                var fileNum = ws.Cell(row, fileNumCol).GetString().Trim();
                if (string.IsNullOrWhiteSpace(fileNum)) continue;
                fileNum = System.Text.RegularExpressions.Regex.Replace(fileNum, @"\.(pdf|docx|tiff|tif|jpg|png)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (!rowMetadata.ContainsKey(fileNum))
                {
                    rawFileNumbers.Add(fileNum);
                    string? title = titleCol > 0 ? ws.Cell(row, titleCol).GetString().Trim() : null;
                    int? year = null;
                    if (yearCol > 0 && int.TryParse(ws.Cell(row, yearCol).GetString().Trim(), out var parsedYear))
                    {
                        year = parsedYear;
                    }
                    string? prevStatus = statusCol > 0 ? ws.Cell(row, statusCol).GetString().Trim() : null;
                    rowMetadata[fileNum] = (title, year, prevStatus);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse upload manifest Excel file.");
            throw;
        }

        if (rawFileNumbers.Count == 0) return Array.Empty<BulkManifestItemDto>();

        var validated = await ValidateFileNumbersAsync(rawFileNumbers, ct);

        var merged = new List<BulkManifestItemDto>(validated.Count);
        foreach (var item in validated)
        {
            if (rowMetadata.TryGetValue(item.FileNumber, out var meta))
            {
                var effectiveTitle = !string.IsNullOrWhiteSpace(item.FileName) ? item.FileName : meta.Title;
                var effectiveYear = item.Year ?? meta.Year;
                bool isAlreadyUploaded = (meta.Status != null &&
                    (meta.Status.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                     meta.Status.StartsWith("SKIPPED", StringComparison.OrdinalIgnoreCase) ||
                     meta.Status.StartsWith("UPLOADED", StringComparison.OrdinalIgnoreCase))) ||
                    item.HasExistingDocument;

                merged.Add(item with
                {
                    FileName = effectiveTitle,
                    Year = effectiveYear,
                    IsAlreadyUploaded = isAlreadyUploaded,
                    PreviousStatus = meta.Status
                });
            }
            else
            {
                merged.Add(item with { IsAlreadyUploaded = item.HasExistingDocument });
            }
        }

        return merged;
    }

    public Task<byte[]> GenerateUploadStatusExcelAsync(IReadOnlyList<BulkManifestUploadStatusItem> items, CancellationToken ct = default)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Document Upload Status");
        ws.ShowGridLines = true;

        var headers = new[]
        {
            "File Number *",
            "File Title / Name",
            "Department",
            "Category",
            "Document Year",
            "Document ID",
            "Status"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138); // Deep Navy
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(15, 23, 42);
        }
        ws.Row(1).Height = 28;

        for (int r = 0; r < items.Count; r++)
        {
            var item = items[r];
            int rowIdx = r + 2;

            ws.Cell(rowIdx, 1).Value = item.FileNumber;
            ws.Cell(rowIdx, 2).Value = item.FileName ?? string.Empty;
            ws.Cell(rowIdx, 3).Value = item.DepartmentName ?? string.Empty;
            ws.Cell(rowIdx, 4).Value = item.CategoryName ?? string.Empty;
            ws.Cell(rowIdx, 5).Value = item.Year?.ToString() ?? string.Empty;
            ws.Cell(rowIdx, 6).Value = item.DocumentId?.ToString() ?? string.Empty;

            var statusCell = ws.Cell(rowIdx, 7);
            statusCell.Value = item.Status;

            if (item.Status.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(240, 253, 244);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(22, 101, 52);
                statusCell.Style.Font.Bold = true;
            }
            else if (item.Status.StartsWith("SKIPPED", StringComparison.OrdinalIgnoreCase))
            {
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(239, 246, 255);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(30, 64, 175);
                statusCell.Style.Font.Bold = true;
            }
            else
            {
                statusCell.Style.Fill.BackgroundColor = XLColor.FromArgb(254, 242, 242);
                statusCell.Style.Font.FontColor = XLColor.FromArgb(153, 27, 27);
                statusCell.Style.Font.Bold = true;
            }

            for (int c = 1; c <= 7; c++)
            {
                ws.Cell(rowIdx, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Cell(rowIdx, c).Style.Border.OutsideBorderColor = XLColor.FromArgb(226, 232, 240);
            }
        }

        ws.Columns().AdjustToContents(10, 60);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return Task.FromResult(ms.ToArray());
    }

    public async Task<IReadOnlyList<BulkManifestItemDto>> ValidateFileNumbersAsync(IReadOnlyList<string> fileNumbers, CancellationToken ct = default)
    {
        if (fileNumbers == null || fileNumbers.Count == 0) return Array.Empty<BulkManifestItemDto>();

        var cleanNumbers = fileNumbers
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (cleanNumbers.Count == 0) return Array.Empty<BulkManifestItemDto>();

        await using var conn = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        var resultsMap = new Dictionary<string, BulkManifestItemDto>(StringComparer.OrdinalIgnoreCase);

        const int chunkSize = 500;
        for (int i = 0; i < cleanNumbers.Count; i += chunkSize)
        {
            var chunk = cleanNumbers.Skip(i).Take(chunkSize).ToList();
            var paramNames = new List<string>();
            var cmd = conn.CreateCommand();

            for (int j = 0; j < chunk.Count; j++)
            {
                var pName = $"@p{j}";
                paramNames.Add(pName);
                var param = cmd.CreateParameter();
                param.ParameterName = pName;
                param.Value = chunk[j];
                cmd.Parameters.Add(param);
            }

            var inClause = string.Join(",", paramNames);
            cmd.CommandText = $@"
                SELECT 
                    idx.iDocIndexId,
                    idx.sFileNumber,
                    idx.sFileName,
                    idx.iDepartmentId,
                    dpt.sDepartmentName,
                    idx.iCategoryId,
                    cat.sCategoryName,
                    idx.iYear,
                    CASE WHEN EXISTS (
                        SELECT 1 FROM [dms].[Documents] d 
                        WHERE (d.iDocIndexId = idx.iDocIndexId OR d.sFileNumber = idx.sFileNumber)
                          AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                          AND d.dFileSize > 0
                    ) THEN 1 ELSE 0 END AS HasDocument,
                    (
                        SELECT TOP 1 d.iDocId FROM [dms].[Documents] d 
                        WHERE (d.iDocIndexId = idx.iDocIndexId OR d.sFileNumber = idx.sFileNumber)
                          AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                        ORDER BY d.iDocId DESC
                    ) AS ExistingDocId
                FROM [dms].[DocumentIndex] idx
                LEFT JOIN [master].[Department] dpt ON idx.iDepartmentId = dpt.iDepartmentId
                LEFT JOIN [master].[Category] cat ON idx.iCategoryId = cat.iCategoryId
                WHERE (idx.bIsActive = 1 OR idx.bIsActive IS NULL)
                  AND idx.sFileNumber IN ({inClause})";

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                int docIndexId = reader.GetInt32(0);
                string fn = reader.GetString(1).Trim();
                string? fileName = reader.IsDBNull(2) ? null : reader.GetString(2);
                int? deptId = reader.IsDBNull(3) ? null : reader.GetInt32(3);
                string? deptName = reader.IsDBNull(4) ? null : reader.GetString(4);
                int? catId = reader.IsDBNull(5) ? null : reader.GetInt32(5);
                string? catName = reader.IsDBNull(6) ? null : reader.GetString(6);
                int? year = reader.IsDBNull(7) ? null : reader.GetInt32(7);
                bool hasDoc = reader.GetInt32(8) == 1;
                int? existingDocId = reader.IsDBNull(9) ? null : reader.GetInt32(9);

                resultsMap[fn] = new BulkManifestItemDto(
                    FileNumber: fn,
                    FileName: fileName,
                    DocIndexId: docIndexId,
                    DepartmentId: deptId,
                    DepartmentName: deptName,
                    CategoryId: catId,
                    CategoryName: catName,
                    Year: year,
                    IsValidIndex: true,
                    HasExistingDocument: hasDoc,
                    ExistingDocId: existingDocId,
                    StatusMessage: hasDoc ? "Already digitized (Version 1 exists)" : "Ready for digitization"
                );
            }
        }

        var finalResults = new List<BulkManifestItemDto>(cleanNumbers.Count);
        foreach (var fn in cleanNumbers)
        {
            if (resultsMap.TryGetValue(fn, out var item))
            {
                finalResults.Add(item);
            }
            else
            {
                finalResults.Add(new BulkManifestItemDto(
                    FileNumber: fn,
                    FileName: null,
                    DocIndexId: null,
                    DepartmentId: null,
                    DepartmentName: null,
                    CategoryId: null,
                    CategoryName: null,
                    Year: null,
                    IsValidIndex: false,
                    HasExistingDocument: false,
                    ExistingDocId: null,
                    StatusMessage: "File Number not found in Physical Document Registry. Needs Supervisor indexing."
                ));
            }
        }

        return finalResults;
    }

    private record ZoneLookupRecord(int Id, string Name);
    private record WardLookupRecord(int Id, string Name, int? WardNumber, int? ZoneId);
    private record DeptLookupRecord(int Id, string Name);
    private record CatLookupRecord(int Id, string Name, int? DepartmentId);
    private record SubCatLookupRecord(int Id, string Name, int CategoryId);
    private record MasterLookupData(
        List<ZoneLookupRecord> Zones,
        List<WardLookupRecord> Wards,
        List<DeptLookupRecord> Departments,
        List<CatLookupRecord> Categories,
        List<SubCatLookupRecord> SubCategories
    );
}
