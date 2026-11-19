using System.Text;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public static class BatchQueryOperations
{
    private const string ExcelMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private sealed record InputOe(string Value, string Sheet, int Row, int Column);

    public static async Task<IResult> ProcessAsync(HttpRequest request, ResourceDb db, long userId)
    {
        if (!request.HasFormContentType || request.Form.Files.Count == 0)
            return Results.BadRequest("请上传 Excel 或 CSV 文件");

        var file = request.Form.Files[0];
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

            var input = new List<InputOe>();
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
                foreach (var column in columns)
                {
                    var cellValue = sheet.Cell(row, column).GetFormattedString();
                    foreach (var oe in OeQueryParser.Split(cellValue))
                        input.Add(new(oe, sheet.Name, row, column));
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
                var normalized = OeNormalizer.Normalize(item.Value);
                List<BatchCandidateDto> candidates;
                if (normalized.Key.Length == 0)
                    candidates = [];
                else
                    candidates = await db.ProductOes.AsNoTracking()
                        .Where(link => link.Oe.MatchKey == normalized.Key && link.Product.IsActive)
                        .OrderBy(link => link.Product.Sku)
                        .Select(link => new BatchCandidateDto(
                            link.Product.Sku,
                            link.Product.Name,
                            link.Product.Brand == null ? null : link.Product.Brand.Name,
                            link.Product.Category == null ? null : link.Product.Category.Name,
                            link.OriginalValue,
                            link.Product.Images.OrderByDescending(image => image.IsPrimary)
                                .ThenBy(image => image.SortOrder).Select(image => (long?)image.Id).FirstOrDefault()))
                        .ToListAsync();

                var invalid = normalized.Key.Length == 0;
                var status = invalid ? "Error" : candidates.Count switch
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
                    OriginalOe = item.Value,
                    StandardizedOe = normalized.Standard,
                    Status = status,
                    MatchCount = candidates.Count,
                    CandidatesJson = System.Text.Json.JsonSerializer.Serialize(candidates),
                    Error = invalid ? "OE 号码格式无效" : null,
                    SourceSheetName = item.Sheet,
                    SourceRowNumber = item.Row,
                    SourceColumnNumber = item.Column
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
        if (original)
            await FillOriginalWorkbookAsync(workbook, task, db, config, imageCache);
        else
            await CreateDetailWorkbookAsync(workbook, task, db, config, imageCache);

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

    private static async Task CreateDetailWorkbookAsync(XLWorkbook workbook, BatchTaskEntity task, ResourceDb db,
        ServerConfig config, Dictionary<long, byte[]?> imageCache)
    {
        var sheet = workbook.AddWorksheet("完整匹配");
        var headers = new[] { "源工作表", "源行号", "原始 OE", "标准 OE", "匹配状态", "匹配数量", "内部 SKU", "匹配 OE", "产品名称", "产品图片", "图片状态", "错误" };
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(1, index + 1).Value = headers[index];
        StyleHeader(sheet.Range(1, 1, 1, headers.Length));

        var row = 2;
        foreach (var result in task.Results.OrderBy(value => value.RowNumber))
        {
            var candidates = DeserializeCandidates(result);
            var count = Math.Max(1, candidates.Count);
            for (var candidateIndex = 0; candidateIndex < count; candidateIndex++)
            {
                var candidate = candidates.Count == 0 ? null : candidates[candidateIndex];
                sheet.Cell(row, 1).Value = result.SourceSheetName;
                sheet.Cell(row, 2).Value = result.SourceRowNumber;
                sheet.Cell(row, 3).Value = result.OriginalOe;
                sheet.Cell(row, 4).Value = result.StandardizedOe;
                sheet.Cell(row, 5).Value = StatusText(result.Status);
                sheet.Cell(row, 6).Value = result.MatchCount;
                sheet.Cell(row, 7).Value = candidate?.Sku;
                sheet.Cell(row, 8).Value = candidate?.MatchedOe;
                sheet.Cell(row, 9).Value = candidate?.Name;
                sheet.Cell(row, 12).Value = result.Error;
                var imageId = candidate?.ImageId;
                if (imageId is not null && await EmbedImageAsync(sheet, row, 10, imageId.Value, db, config, imageCache))
                {
                    sheet.Cell(row, 11).Value = "已嵌入";
                    sheet.Row(row).Height = 48;
                }
                else if (imageId is not null)
                    sheet.Cell(row, 11).Value = "图片不可读取";
                else
                    sheet.Cell(row, 11).Value = candidate is null ? "无匹配产品" : "无图片";
                row++;
            }
        }
        sheet.Columns(1, headers.Length).AdjustToContents(10, 42);
        sheet.Column(10).Width = 14;
    }

    private static async Task FillOriginalWorkbookAsync(XLWorkbook workbook, BatchTaskEntity task, ResourceDb db,
        ServerConfig config, Dictionary<long, byte[]?> imageCache)
    {
        // 每个 OE-候选组合占一组追加列，确保一行多个编号和多候选时图片仍与 SKU 对应。
        var resultsBySheetRow = task.Results.Where(result => result.SourceSheetName is not null && result.SourceRowNumber is not null)
            .GroupBy(result => (result.SourceSheetName!, result.SourceRowNumber!.Value))
            .ToDictionary(group => group.Key, group => group.OrderBy(result => result.SourceColumnNumber).ThenBy(result => result.RowNumber).ToArray());

        foreach (var sheet in workbook.Worksheets)
        {
            var columns = sheet.Row(1).CellsUsed().Where(cell => IsOeHeader(cell.GetString()))
                .Select(cell => cell.Address.ColumnNumber).ToArray();
            if (columns.Length == 0)
                continue;

            var maxResultGroups = resultsBySheetRow.Where(entry => entry.Key.Item1 == sheet.Name)
                .Select(entry => entry.Value.Sum(result => Math.Max(1, DeserializeCandidates(result).Count)))
                .DefaultIfEmpty(0).Max();
            if (maxResultGroups == 0)
                continue;

            var firstColumn = (sheet.LastColumnUsed()?.ColumnNumber() ?? 0) + 1;
            for (var group = 0; group < maxResultGroups; group++)
            {
                var baseColumn = firstColumn + group * 6;
                sheet.Cell(1, baseColumn).Value = $"匹配状态 {group + 1}";
                sheet.Cell(1, baseColumn + 1).Value = $"内部 SKU {group + 1}";
                sheet.Cell(1, baseColumn + 2).Value = $"匹配 OE {group + 1}";
                sheet.Cell(1, baseColumn + 3).Value = $"产品名称 {group + 1}";
                sheet.Cell(1, baseColumn + 4).Value = $"图片 {group + 1}";
                sheet.Cell(1, baseColumn + 5).Value = $"图片状态 {group + 1}";
            }
            StyleHeader(sheet.Range(1, firstColumn, 1, firstColumn + maxResultGroups * 6 - 1));

            foreach (var entry in resultsBySheetRow.Where(entry => entry.Key.Item1 == sheet.Name))
            {
                var targetColumn = firstColumn;
                foreach (var result in entry.Value)
                {
                    var candidates = DeserializeCandidates(result);
                    if (candidates.Count == 0)
                    {
                        sheet.Cell(entry.Key.Item2, targetColumn).Value = StatusText(result.Status);
                        sheet.Cell(entry.Key.Item2, targetColumn + 2).Value = result.OriginalOe;
                        sheet.Cell(entry.Key.Item2, targetColumn + 5).Value = "无匹配产品";
                        targetColumn += 6;
                        continue;
                    }

                    foreach (var candidate in candidates)
                    {
                        sheet.Cell(entry.Key.Item2, targetColumn).Value = StatusText(result.Status);
                        sheet.Cell(entry.Key.Item2, targetColumn + 1).Value = candidate.Sku;
                        sheet.Cell(entry.Key.Item2, targetColumn + 2).Value = candidate.MatchedOe;
                        sheet.Cell(entry.Key.Item2, targetColumn + 3).Value = candidate.Name;
                        var imageId = candidate.ImageId;
                        if (imageId is not null && await EmbedImageAsync(sheet, entry.Key.Item2, targetColumn + 4, imageId.Value, db, config, imageCache))
                        {
                            sheet.Cell(entry.Key.Item2, targetColumn + 5).Value = "已嵌入";
                            sheet.Row(entry.Key.Item2).Height = Math.Max(sheet.Row(entry.Key.Item2).Height, 48);
                        }
                        else
                            sheet.Cell(entry.Key.Item2, targetColumn + 5).Value = imageId is null ? "无图片" : "图片不可读取";
                        targetColumn += 6;
                    }
                }
            }
            sheet.Columns(firstColumn, firstColumn + maxResultGroups * 6 - 1).AdjustToContents(10, 32);
            for (var group = 0; group < maxResultGroups; group++)
                sheet.Column(firstColumn + group * 6 + 4).Width = 14;
        }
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
