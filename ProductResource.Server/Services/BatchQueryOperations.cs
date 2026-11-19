using System.Text;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Linq.Expressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public static class BatchQueryOperations
{
    private const string ExcelMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private sealed record InputRow(string Sheet, int Row, string OriginalOe, string[] Oes);
    private sealed record CandidateMatch(long ProductId, string Sku, string Name, string? Brand, string? Category,
        string MatchedOe, long? ImageId, List<FieldValueSnapshot> FieldValues);
    private sealed record FieldValueSnapshot(long FieldId, string Value);
    private sealed record ExportRow(int RowNumber, string? SheetName, int? SourceRow, string OriginalOe,
        string StandardizedOe, string Status, int MatchCount, IReadOnlyList<BatchCandidateDto> Candidates, string? Error);

    public static async Task<IResult> ProcessAsync(HttpRequest request, ResourceDb db, long userId)
    {
        if (!request.HasFormContentType)
            return Results.BadRequest("请上传 Excel 或 CSV 文件");

        var form = await request.ReadFormAsync();
        if (form.Files.Count == 0) return Results.BadRequest("请上传 Excel 或 CSV 文件");
        var savedSettings = await db.Users.AsNoTracking().Where(user => user.Id == userId)
            .Select(user => new BatchQuerySettingsDto(user.BatchFuzzyMatchEnabled, user.BatchFuzzyMatchThreshold))
            .FirstOrDefaultAsync() ?? new BatchQuerySettingsDto(false, 80);
        var fuzzyEnabled = bool.TryParse(form["fuzzyMatchEnabled"], out var submittedEnabled)
            ? submittedEnabled : savedSettings.FuzzyMatchEnabled;
        var fuzzyThreshold = int.TryParse(form["fuzzyMatchThreshold"], out var submittedThreshold)
            ? submittedThreshold : savedSettings.FuzzyMatchThreshold;
        if (fuzzyThreshold is < 0 or > 100)
            return Results.BadRequest("模糊匹配阈值必须在 0% 到 100% 之间");

        var file = form.Files[0];
        var extension = Path.GetExtension(file.FileName);
        if (!extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".csv", StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest("仅支持 XLSX 或 CSV 文件");

        byte[] sourceBytes;
        using (var stream = new MemoryStream())
        {
            await file.CopyToAsync(stream);
            sourceBytes = stream.ToArray();
        }

        XLWorkbook workbook;
        try
        {
            workbook = extension.Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? LoadCsv(sourceBytes)
                : new XLWorkbook(new MemoryStream(sourceBytes));
        }
        catch
        {
            return Results.BadRequest("文件格式无法读取");
        }

        using (workbook)
        {
            if (extension.Equals(".csv", StringComparison.OrdinalIgnoreCase))
            {
                using var converted = new MemoryStream();
                workbook.SaveAs(converted);
                sourceBytes = converted.ToArray();
            }

            var input = new List<InputRow>();
            var querySheets = new List<(IXLWorksheet Sheet, int[] Columns)>();
            // 只扫描标题明确标记 OE 或零件号的列，并记录单元格位置以便回填客户原表。
            foreach (var sheet in workbook.Worksheets)
            {
                var columns = sheet.Row(1).CellsUsed()
                    .Where(cell => IsOeHeader(cell.GetString()))
                    .Select(cell => cell.Address.ColumnNumber)
                    .ToArray();
                if (columns.Length == 0)
                    continue;

                querySheets.Add((sheet, columns));
                var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
                for (var row = 2; row <= lastRow; row++)
                {
                    var cellValues = columns.Select(column => sheet.Cell(row, column).GetFormattedString())
                        .Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
                    if (cellValues.Length == 0) continue;
                    var terms = cellValues.SelectMany(OeQueryParser.Split).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    input.Add(new(sheet.Name, row, string.Join(Environment.NewLine, cellValues), terms));
                }
            }

            if (querySheets.Count == 0)
                return Results.BadRequest("没有找到表头标记为 OE、OE 号或零件号的列");
            if (input.Count == 0)
                return Results.BadRequest("已识别 OE 列，但没有可查询的 OE 号码");

            var task = new BatchTaskEntity
            {
                UserId = userId,
                FileName = Path.GetFileName(file.FileName),
                SourceWorkbook = sourceBytes
            };
            var rowNumber = 0;
            foreach (var item in input)
            {
                rowNumber++;
                var keys = item.Oes.Select(oe => OeNormalizer.Normalize(oe).Key)
                    .Where(key => key.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
                var links = new List<ProductOeEntity>();
                foreach (var key in keys)
                {
                    var matchesForOe = await ProductOeQuery(db)
                        .Where(link => link.Oe.MatchKey == key && link.Product.IsActive)
                        .ToListAsync();
                    links.AddRange(matchesForOe);
                }
                if (fuzzyEnabled && fuzzyThreshold > 0)
                {
                    var grams = keys.SelectMany(key => GetFuzzyNgrams(key, fuzzyThreshold))
                        .Distinct(StringComparer.Ordinal).ToArray();
                    if (grams.Length > 0)
                        links.AddRange(await ProductOeQuery(db)
                            .Where(link => link.Product.IsActive)
                            .Where(BuildFuzzyPredicate(grams))
                            .ToListAsync());
                }
                var matches = links.Select(link => new CandidateMatch(
                        link.ProductId,
                        link.Product.Sku,
                        link.Product.Name,
                        link.Product.Brand == null ? null : link.Product.Brand.Name,
                        link.Product.Category == null ? null : link.Product.Category.Name,
                        link.Oe.StandardValue,
                        link.Product.Images.OrderByDescending(image => image.IsPrimary)
                            .ThenBy(image => image.SortOrder).Select(image => (long?)image.Id).FirstOrDefault(),
                        link.Product.FieldValues.Where(value => value.Field.IsActive && value.Field.SystemKey == null)
                            .Select(value => new FieldValueSnapshot(value.FieldId, value.Value)).ToList())).ToArray();
                var candidates = MergeCandidates(matches.GroupBy(match => match.ProductId).Select(group =>
                {
                    var first = group.First();
                    return new BatchCandidateDto(first.Sku, first.Name, first.Brand, first.Category,
                        string.Join("；", group.Select(match => match.MatchedOe).Distinct(StringComparer.OrdinalIgnoreCase)),
                        first.ImageId, first.ProductId, first.FieldValues.ToDictionary(value => value.FieldId.ToString(), value => value.Value));
                }));
                var invalid = keys.Length == 0;
                var status = invalid ? "Error" : candidates.Length switch
                {
                    1 => "Unique",
                    > 1 => "Multiple",
                    _ => "Unmatched"
                };
                if (status == "Unique") task.UniqueMatches++;
                else if (status == "Multiple") task.MultipleMatches++;
                else if (status == "Unmatched") task.Unmatched++;
                else task.Errors++;

                task.Results.Add(new BatchResultEntity
                {
                    RowNumber = rowNumber,
                    OriginalOe = item.OriginalOe,
                    StandardizedOe = candidates.Length == 0 ? null : string.Join("；", candidates.Select(candidate => candidate.MatchedOe).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)),
                    Status = status,
                    MatchCount = candidates.Length,
                    CandidatesJson = System.Text.Json.JsonSerializer.Serialize(candidates),
                    Error = invalid ? "OE 号码格式无效" : null,
                    SourceSheetName = item.Sheet,
                    SourceRowNumber = item.Row,
                    SourceColumnNumber = null
                });
            }

            task.TotalRows = input.Count;
            db.BatchTasks.Add(task);
            await db.SaveChangesAsync();
            return Results.Ok(DtoMapper.Task(task));
        }
    }

    public static async Task<IResult> ExportAsync(long id, HttpRequest request, ResourceDb db, ServerConfig config, long userId, bool isAdmin)
    {
        var task = await db.BatchTasks.Include(value => value.Results)
            .FirstOrDefaultAsync(value => value.Id == id && (value.UserId == userId || isAdmin));
        if (task is null)
            return Results.NotFound();

        var format = request.Query["format"].ToString();
        var original = format.Equals("original", StringComparison.OrdinalIgnoreCase);
        if (!original && format.Length > 0 && !format.Equals("detail", StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest("导出格式只能是 original 或 detail");
        if (original && task.SourceWorkbook is null)
            return Results.BadRequest("该历史任务创建于原格式导出功能上线前，请重新导入文件后导出原格式");

        using var workbook = original
            ? new XLWorkbook(new MemoryStream(task.SourceWorkbook!))
            : new XLWorkbook();
        var imageCache = new Dictionary<long, byte[]?>();
        var selectedFields = await GetSelectedExportFieldsAsync(db);
        if (original)
            await FillOriginalWorkbookAsync(workbook, task, db, config, imageCache, selectedFields);
        else
            await CreateDetailWorkbookAsync(workbook, task, db, config, imageCache, selectedFields);

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        var suffix = original ? "原格式" : "完整匹配";
        return Results.File(output.ToArray(), ExcelMime, $"OE匹配结果-{task.Id}-{suffix}.xlsx");
    }

    private static XLWorkbook LoadCsv(byte[] bytes)
    {
        var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("客户清单");
        using var stream = new MemoryStream(bytes);
        using var parser = new TextFieldParser(stream, Encoding.UTF8);
        parser.TextFieldType = FieldType.Delimited;
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        var row = 1;
        while (!parser.EndOfData)
        {
            var values = parser.ReadFields() ?? [];
            for (var column = 0; column < values.Length; column++)
                sheet.Cell(row, column + 1).Value = values[column];
            row++;
        }
        return workbook;
    }

    public static bool IsOeHeader(string value)
    {
        var header = new string(value.Trim().ToLowerInvariant()
            .Where(character => !char.IsWhiteSpace(character) && character is not '.' and not '_' and not '-')
            .ToArray());
        return header is "oe" or "oe号" or "oe号码" or "oenumber" or "oenumbers" or "oeno" or "零件号" ||
               header.Contains("oe", StringComparison.Ordinal) ||
               header.Contains("oe号", StringComparison.Ordinal) ||
               header.Contains("零件号", StringComparison.Ordinal);
    }

    public static int RequiredFuzzyRunLength(string inputOe, int threshold)
    {
        if (threshold is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(threshold));
        if (threshold == 0) return 0;
        var key = OeNormalizer.Normalize(inputOe).Key;
        if (key.Length == 0) return 0;
        // OE 长度必须取整数位数，按四舍五入计算并保证非零阈值至少命中一位。
        return Math.Max(1, (key.Length * threshold + 50) / 100);
    }

    public static string[] GetFuzzyNgrams(string inputOe, int threshold)
    {
        var key = OeNormalizer.Normalize(inputOe).Key;
        var runLength = RequiredFuzzyRunLength(key, threshold);
        if (runLength == 0 || runLength > key.Length) return [];
        return Enumerable.Range(0, key.Length - runLength + 1)
            .Select(index => key.Substring(index, runLength))
            .Distinct(StringComparer.Ordinal).ToArray();
    }

    private static IQueryable<ProductOeEntity> ProductOeQuery(ResourceDb db) => db.ProductOes.AsNoTracking()
        .Include(link => link.Oe)
        .Include(link => link.Product).ThenInclude(product => product.Brand)
        .Include(link => link.Product).ThenInclude(product => product.Category)
        .Include(link => link.Product).ThenInclude(product => product.Images)
        .Include(link => link.Product).ThenInclude(product => product.FieldValues).ThenInclude(value => value.Field);

    // 将连续片段组合成 OR 查询，让数据库索引和 contains 搜索处理模糊候选。
    private static Expression<Func<ProductOeEntity, bool>> BuildFuzzyPredicate(string[] grams)
    {
        var link = Expression.Parameter(typeof(ProductOeEntity), "link");
        var oe = Expression.Property(link, nameof(ProductOeEntity.Oe));
        var matchKey = Expression.Property(oe, nameof(OeEntity.MatchKey));
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        Expression body = Expression.Constant(false);
        foreach (var gram in grams)
            body = Expression.OrElse(body, Expression.Call(matchKey, contains, Expression.Constant(gram)));
        return Expression.Lambda<Func<ProductOeEntity, bool>>(body, link);
    }

    public static async Task<BatchExportFieldsDto> GetExportFieldsAsync(ResourceDb db)
    {
        var available = await GetAvailableExportFieldsAsync(db);
        var setting = await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(value => value.Key == "BatchQueryExportFields");
        var selected = System.Text.Json.JsonSerializer.Deserialize<string[]>(setting?.Value ?? "[\"sku\",\"matchedOe\",\"name\",\"image\"]") ?? [];
        return new(available, selected.Intersect(available.Select(value => value.Key), StringComparer.Ordinal).Distinct(StringComparer.Ordinal).ToArray());
    }

    public static async Task<BatchExportFieldDto[]> GetAvailableExportFieldsAsync(ResourceDb db)
    {
        var fields = await db.ProductFields.AsNoTracking().Where(field => field.IsActive && field.SystemKey == null)
            .OrderBy(field => field.Id).Select(field => new BatchExportFieldDto("field:" + field.Id, field.Name)).ToArrayAsync();
        return [
            new("sku", "内部 SKU"), new("matchedOe", "匹配 OE"), new("name", "产品名称"),
            new("brand", "品牌"), new("category", "分类"), new("image", "产品图片", true), .. fields
        ];
    }

    public static async Task<BatchExportFieldDto[]> GetSelectedExportFieldsAsync(ResourceDb db)
    {
        var configuration = await GetExportFieldsAsync(db);
        return configuration.AvailableFields.Where(field => configuration.SelectedFields.Contains(field.Key, StringComparer.Ordinal)).ToArray();
    }

    public static IReadOnlyList<BatchResultDto> ToResultDtos(BatchTaskEntity task)
    {
        using var sourceWorkbook = task.SourceWorkbook is null ? null : new XLWorkbook(new MemoryStream(task.SourceWorkbook));
        return BuildExportRows(task, sourceWorkbook).Select(row => new BatchResultDto(row.RowNumber, row.OriginalOe,
            row.Candidates.Count == 0 ? "无" : row.StandardizedOe, row.Status, row.MatchCount, row.Candidates, row.Error)).ToArray();
    }

    public static BatchCandidateDto[] MergeCandidates(IEnumerable<BatchCandidateDto> candidates) => candidates
        .GroupBy(candidate => candidate.ProductId > 0
            ? "id:" + candidate.ProductId
            : "sku:" + candidate.Sku.Trim().ToUpperInvariant() + "|" + candidate.Name + "|" + candidate.Brand + "|" + candidate.Category + "|" + candidate.ImageId)
        .Select(candidateGroup =>
        {
            var first = candidateGroup.First();
            return first with
            {
                MatchedOe = string.Join("；", candidateGroup.Select(candidate => candidate.MatchedOe)
                    .Where(value => !string.IsNullOrWhiteSpace(value)).SelectMany(value => value!.Split('；'))
                    .Distinct(StringComparer.OrdinalIgnoreCase)),
                FieldValues = candidateGroup.SelectMany(candidate => candidate.FieldValues ?? new Dictionary<string, string>())
                    .GroupBy(value => value.Key, StringComparer.Ordinal).ToDictionary(value => value.Key, value => value.First().Value)
            };
        }).OrderBy(candidate => candidate.Sku, StringComparer.OrdinalIgnoreCase).ToArray();

    private static List<ExportRow> BuildExportRows(BatchTaskEntity task, XLWorkbook? sourceWorkbook)
    {
        var rows = new List<ExportRow>();
        var groups = task.Results.OrderBy(result => result.RowNumber).GroupBy(result =>
            result.SourceSheetName is not null && result.SourceRowNumber is not null
                ? (Sheet: result.SourceSheetName, Row: result.SourceRowNumber.Value)
                : (Sheet: "", Row: result.RowNumber));
        foreach (var group in groups)
        {
            var resultList = group.ToArray();
            var candidates = MergeCandidates(resultList.SelectMany(DeserializeCandidates));
            var original = ReadOriginalOe(sourceWorkbook, group.Key.Sheet, group.Key.Row)
                ?? string.Join(Environment.NewLine, resultList.Select(result => result.OriginalOe).Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal));
            var status = candidates.Length switch { 0 when resultList.All(result => result.Status == "Error") => "Error", 0 => "Unmatched", 1 => "Unique", _ => "Multiple" };
            rows.Add(new(resultList[0].RowNumber, group.Key.Sheet.Length == 0 ? resultList[0].SourceSheetName : group.Key.Sheet,
                group.Key.Row, original, string.Join("；", candidates.Select(candidate => candidate.MatchedOe)
                    .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)),
                status, candidates.Length, candidates, resultList.Select(result => result.Error).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))));
        }
        return rows;
    }

    private static string? ReadOriginalOe(XLWorkbook? workbook, string sheetName, int sourceRow)
    {
        if (workbook is null || sheetName.Length == 0 || !workbook.TryGetWorksheet(sheetName, out var sheet)) return null;
        var values = sheet.Row(1).CellsUsed().Where(cell => IsOeHeader(cell.GetString()))
            .Select(cell => sheet.Cell(sourceRow, cell.Address.ColumnNumber).GetFormattedString())
            .Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        return values.Length == 0 ? null : string.Join(Environment.NewLine, values);
    }

    private static async Task CreateDetailWorkbookAsync(XLWorkbook workbook, BatchTaskEntity task, ResourceDb db,
        ServerConfig config, Dictionary<long, byte[]?> imageCache, BatchExportFieldDto[] selectedFields)
    {
        using var source = task.SourceWorkbook is null ? null : new XLWorkbook(new MemoryStream(task.SourceWorkbook));
        var rows = BuildExportRows(task, source);
        var sheet = workbook.AddWorksheet("完整匹配");
        var maxCandidates = rows.Select(row => row.Candidates.Count).DefaultIfEmpty(0).Max();
        var headers = FixedExportHeaders().Concat(CandidateHeaders(selectedFields, maxCandidates)).ToArray();
        for (var index = 0; index < headers.Length; index++) sheet.Cell(1, index + 1).Value = headers[index];
        StyleHeader(sheet.Range(1, 1, 1, headers.Length));
        sheet.Row(1).Height = 36;
        var rowNumber = 2;
        foreach (var result in rows)
        {
            WriteFixedExportValues(sheet, rowNumber, result);
            for (var candidateIndex = 0; candidateIndex < result.Candidates.Count; candidateIndex++)
                await WriteCandidateFieldsAsync(sheet, rowNumber, FixedExportHeaders().Length + candidateIndex * selectedFields.Length + 1,
                    result.Candidates[candidateIndex], selectedFields, db, config, imageCache);
            StyleExportRow(sheet, rowNumber, headers.Length);
            rowNumber++;
        }
        if (headers.Length > 0) sheet.Columns(1, headers.Length).Width = 22;
        sheet.SheetView.FreezeRows(1);
    }

    private static async Task FillOriginalWorkbookAsync(XLWorkbook workbook, BatchTaskEntity task, ResourceDb db,
        ServerConfig config, Dictionary<long, byte[]?> imageCache, BatchExportFieldDto[] selectedFields)
    {
        // 原格式保留客户行，固定匹配信息和各候选产品信息均追加到同一行。
        var rows = BuildExportRows(task, workbook);
        var originalCandidateFields = selectedFields.Where(field => field.Key != "matchedOe").ToArray();
        foreach (var sheet in workbook.Worksheets)
        {
            var sheetRows = rows.Where(row => row.SheetName == sheet.Name && row.SourceRow is not null).ToArray();
            if (sheetRows.Length == 0) continue;
            var maxCandidates = sheetRows.Select(row => row.Candidates.Count).DefaultIfEmpty(0).Max();
            var firstColumn = (sheet.LastColumnUsed()?.ColumnNumber() ?? 0) + 1;
            var headers = OriginalExportHeaders().Concat(CandidateHeaders(originalCandidateFields, maxCandidates)).ToArray();
            for (var index = 0; index < headers.Length; index++) sheet.Cell(1, firstColumn + index).Value = headers[index];
            StyleHeader(sheet.Range(1, firstColumn, 1, firstColumn + headers.Length - 1));
            foreach (var result in sheetRows)
            {
                var targetRow = result.SourceRow!.Value;
                WriteOriginalExportValues(sheet, targetRow, result, firstColumn - 1);
                for (var candidateIndex = 0; candidateIndex < result.Candidates.Count; candidateIndex++)
                    await WriteCandidateFieldsAsync(sheet, targetRow,
                        firstColumn + OriginalExportHeaders().Length + candidateIndex * originalCandidateFields.Length,
                        result.Candidates[candidateIndex], originalCandidateFields, db, config, imageCache);
                StyleExportRow(sheet, targetRow, headers.Length, firstColumn - 1);
            }
            sheet.Row(1).Height = 36;
            sheet.Columns(firstColumn, firstColumn + headers.Length - 1).Width = 22;
        }
    }

    private static string[] OriginalExportHeaders() => ["标准 OE", "匹配状态", "匹配数量", "错误"];

    private static void WriteOriginalExportValues(IXLWorksheet sheet, int row, ExportRow result, int columnOffset)
    {
        sheet.Cell(row, columnOffset + 1).Value = result.Candidates.Count == 0 ? "无" : result.StandardizedOe;
        sheet.Cell(row, columnOffset + 2).Value = StatusText(result.Status);
        sheet.Cell(row, columnOffset + 3).Value = result.MatchCount;
        sheet.Cell(row, columnOffset + 4).Value = result.Error;
    }

    private static string[] FixedExportHeaders() => ["源工作表", "源行号", "原始 OE", "标准 OE", "匹配状态", "匹配数量", "错误"];

    private static string[] CandidateHeaders(BatchExportFieldDto[] selectedFields, int candidateCount)
    {
        var headers = new List<string>();
        for (var candidate = 1; candidate <= candidateCount; candidate++)
        foreach (var field in selectedFields)
            headers.Add($"{field.Name} {candidate}");
        return headers.ToArray();
    }

    private static void WriteFixedExportValues(IXLWorksheet sheet, int row, ExportRow result, int columnOffset = 0)
    {
        sheet.Cell(row, columnOffset + 1).Value = result.SheetName;
        sheet.Cell(row, columnOffset + 2).Value = result.SourceRow;
        sheet.Cell(row, columnOffset + 3).Value = result.OriginalOe;
        sheet.Cell(row, columnOffset + 4).Value = result.Candidates.Count == 0 ? "无" : result.StandardizedOe;
        sheet.Cell(row, columnOffset + 5).Value = StatusText(result.Status);
        sheet.Cell(row, columnOffset + 6).Value = result.MatchCount;
        sheet.Cell(row, columnOffset + 7).Value = result.Error;
    }

    private static async Task WriteCandidateFieldsAsync(IXLWorksheet sheet, int row, int firstColumn,
        BatchCandidateDto candidate, BatchExportFieldDto[] selectedFields, ResourceDb db, ServerConfig config,
        Dictionary<long, byte[]?> imageCache)
    {
        for (var index = 0; index < selectedFields.Length; index++)
        {
            var key = selectedFields[index].Key;
            var cell = sheet.Cell(row, firstColumn + index);
            switch (key)
            {
                case "sku": cell.Value = candidate.Sku; break;
                case "matchedOe": cell.Value = candidate.MatchedOe ?? "无"; break;
                case "name": cell.Value = candidate.Name; break;
                case "brand": cell.Value = candidate.Brand ?? ""; break;
                case "category": cell.Value = candidate.Category ?? ""; break;
                case "image":
                    if (candidate.ImageId is null) cell.Value = "无图片";
                    else if (!await EmbedImageAsync(sheet, row, firstColumn + index, candidate.ImageId.Value, db, config, imageCache))
                        cell.Value = "图片不可读取";
                    break;
                default:
                    if (key.StartsWith("field:", StringComparison.Ordinal))
                        cell.Value = candidate.FieldValues?.GetValueOrDefault(key[6..]) ?? "";
                    break;
            }
        }
    }

    private static void StyleExportRow(IXLWorksheet sheet, int row, int columnCount, int columnOffset = 0)
    {
        if (columnCount == 0) return;
        var range = sheet.Range(row, columnOffset + 1, row, columnOffset + columnCount);
        range.Style.Alignment.WrapText = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Row(row).Height = 56;
    }

    private static async Task<bool> EmbedImageAsync(IXLWorksheet sheet, int row, int column, long imageId,
        ResourceDb db, ServerConfig config, Dictionary<long, byte[]?> imageCache)
    {
        // NAS 路径需限制在配置根目录内；图片内容缓存到本次导出结束。
        if (!imageCache.TryGetValue(imageId, out var bytes))
        {
            var image = await db.Images.AsNoTracking().FirstOrDefaultAsync(value => value.Id == imageId);
            if (image is not null && image.SourceType.Equals("Nas", StringComparison.OrdinalIgnoreCase))
            {
                var root = Path.GetFullPath(config.NasPath);
                var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
                var path = Path.GetFullPath(Path.Combine(root, image.Location));
                if (path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                    bytes = await File.ReadAllBytesAsync(path);
            }
            else if (image is not null && image.SourceType.Equals("Url", StringComparison.OrdinalIgnoreCase))
                bytes = await DownloadPublicImageAsync(image.Location);
            imageCache[imageId] = bytes;
        }
        if (bytes is null || bytes.Length == 0)
            return false;

        try
        {
            using var imageStream = new MemoryStream(bytes);
            var picture = sheet.AddPicture(imageStream);
            picture.MoveTo(sheet.Cell(row, column));
            var scale = Math.Min(80d / picture.Width, 54d / picture.Height);
            picture.Width = Math.Max(1, (int)Math.Round(picture.Width * scale));
            picture.Height = Math.Max(1, (int)Math.Round(picture.Height * scale));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static List<BatchCandidateDto> DeserializeCandidates(BatchResultEntity result) =>
        System.Text.Json.JsonSerializer.Deserialize<List<BatchCandidateDto>>(result.CandidatesJson) ?? [];

    // 外链图片仅访问公网 80/443 端口并固定到已验证的公网 IP，防止导出形成内网代理。
    private static async Task<byte[]?> DownloadPublicImageAsync(string location)
    {
        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            (uri.Scheme == "http" && uri.Port != 80) || (uri.Scheme == "https" && uri.Port != 443))
            return null;
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost);
            var address = addresses.FirstOrDefault(IsPublicAddress);
            if (address is null)
                return null;

            using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false };
            handler.ConnectCallback = async (context, cancellationToken) =>
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 10 * 1024 * 1024 };
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > 10_485_760 ||
                response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
                return null;
            await using var input = await response.Content.ReadAsStreamAsync();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            while (true)
            {
                var read = await input.ReadAsync(buffer);
                if (read == 0) break;
                if (output.Length + read > 10 * 1024 * 1024) return null;
                await output.WriteAsync(buffer.AsMemory(0, read));
            }
            return output.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var first = address.GetAddressBytes()[0];
            return !IPAddress.IsLoopback(address) && !address.IsIPv6LinkLocal && !address.IsIPv6SiteLocal &&
                   !address.IsIPv6Multicast && (first & 0xFE) != 0xFC;
        }
        var bytes = address.GetAddressBytes();
        return bytes[0] is not (0 or 10 or 127 or >= 224) &&
               !(bytes[0] == 169 && bytes[1] == 254) &&
               !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
               !(bytes[0] == 192 && bytes[1] == 168) &&
               !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
               !(bytes[0] == 198 && bytes[1] is 18 or 19);
    }

    private static string StatusText(string status) => status switch
    {
        "Unique" => "唯一匹配",
        "Multiple" => "多个匹配",
        "Error" => "格式错误",
        _ => "未匹配"
    };

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Alignment.WrapText = true;
        range.Style.Fill.BackgroundColor = XLColor.LightBlue;
    }
}
