using ProductResource.Server.Services;
using ProductResource.Server;
using ProductResource.Contracts;
using ClosedXML.Excel;
using System.IO;

namespace ProductResource.Tests;

public sealed class OeNormalizerTests
{
    [Theory]
    [InlineData(" ABC-123 ", "ABC-123", "ABC123")]
    [InlineData("abc 123", "ABC123", "ABC123")]
    [InlineData("ＡＢＣ—１２３", "ABC-123", "ABC123")]
    public void Normalize_UnifiesVariants(string input, string expectedStandard, string expectedKey)
    {
        var result = OeNormalizer.Normalize(input);
        Assert.Equal(expectedStandard, result.Standard);
        Assert.Equal(expectedKey, result.Key);
    }

    [Theory]
    [InlineData("101002101/20135", 2)]
    [InlineData("101002101\\20135", 2)]
    [InlineData("101002101;20135", 2)]
    [InlineData("101002101；20135", 2)]
    [InlineData("101002101、20135", 2)]
    [InlineData("101002101,20135", 2)]
    [InlineData("101002101\r\n20135", 2)]
    public void OeQueryParser_SplitsPastedLists(string input, int expectedCount)
    {
        Assert.Equal(expectedCount, OeQueryParser.Split(input).Length);
    }

    [Fact]
    public void OeQueryParser_PreservesInnerOeFormattingAndDropsBlankTokens()
    {
        Assert.Equal(["ABC-123", "XYZ 456"], OeQueryParser.Split(" / ABC-123 ; ; XYZ 456 / "));
    }

    // 模糊阈值按输入 OE 紧凑键长度四舍五入为连续命中位数。
    [Theory]
    [InlineData("1234567890", 80, 8)]
    [InlineData("123456789", 80, 7)]
    [InlineData("AB-12 34", 75, 5)]
    [InlineData("1234567890", 100, 10)]
    public void BatchFuzzyMatch_RequiresThresholdLength(string input, int threshold, int expectedLength)
    {
        Assert.Equal(expectedLength, BatchQueryOperations.RequiredFuzzyRunLength(input, threshold));
    }

    [Fact]
    public void BatchFuzzyMatch_ZeroThresholdProducesNoFuzzyTerms()
    {
        Assert.Empty(BatchQueryOperations.GetFuzzyNgrams("ABC-123", 0));
    }

    [Fact]
    public void BatchFuzzyMatch_BuildsEveryContinuousWindowAfterNormalization()
    {
        Assert.Equal(["ABC", "BC1", "C12", "123"], BatchQueryOperations.GetFuzzyNgrams("AB-C 123", 50));
    }

    // 一个源行多个 OE 命中同一产品时只保留一个候选，并合并命中的维护端 OE。
    [Fact]
    public void BatchCandidateMerge_DeduplicatesProductsAndKeepsMatchedOesAndFields()
    {
        var merged = BatchQueryOperations.MergeCandidates([
            new BatchCandidateDto("SKU-1", "产品", "品牌", null, "OE-1", 10, 42, new Dictionary<string, string> { ["7"] = "A" }),
            new BatchCandidateDto("SKU-1", "产品", "品牌", null, "OE-2", 10, 42, new Dictionary<string, string> { ["8"] = "B" }),
            new BatchCandidateDto("SKU-2", "另一产品", null, null, "OE-3", null, 43)
        ]);

        Assert.Equal(2, merged.Length);
        Assert.Equal("OE-1；OE-2", merged[0].MatchedOe);
        Assert.Equal(new Dictionary<string, string> { ["7"] = "A", ["8"] = "B" }, merged[0].FieldValues);
        Assert.Equal("SKU-2", merged[1].Sku);
    }

    // 旧版按 OE 拆存的历史结果在读取时也折叠回单个 Excel 源行。
    [Fact]
    public void BatchTaskResults_KeepSourceRowAndMergeItsCandidates()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("客户清单");
        sheet.Cell(1, 1).Value = "OE号";
        sheet.Cell(2, 1).Value = "AA-1/BB-1";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var task = new BatchTaskEntity
        {
            SourceWorkbook = stream.ToArray(),
            Results =
            [
                new BatchResultEntity { RowNumber = 1, OriginalOe = "AA-1", SourceSheetName = "客户清单", SourceRowNumber = 2, CandidatesJson = System.Text.Json.JsonSerializer.Serialize(new[] { new BatchCandidateDto("SKU-1", "产品", null, null, "AA-1", null, 5) }) },
                new BatchResultEntity { RowNumber = 2, OriginalOe = "BB-1", SourceSheetName = "客户清单", SourceRowNumber = 2, CandidatesJson = System.Text.Json.JsonSerializer.Serialize(new[] { new BatchCandidateDto("SKU-1", "产品", null, null, "BB-1", null, 5) }) }
            ]
        };

        var results = BatchQueryOperations.ToResultDtos(task);

        var result = Assert.Single(results);
        Assert.Equal("AA-1/BB-1", result.OriginalOe);
        Assert.Equal("AA-1；BB-1", result.StandardizedOe);
        Assert.Equal(1, result.MatchCount);
        Assert.Single(result.Candidates);
    }

    [Fact]
    public void BatchExport_MatchedOeHighlightsOnlyLongestMatchedSubstring()
    {
        using var workbook = new XLWorkbook();
        var cell = workbook.AddWorksheet("导出").Cell(1, 1);
        var color = XLColor.FromHtml("#C62828");

        BatchQueryOperations.WriteMatchedOes(cell, "XYZ-ABC-123", "XYZ-ABC-123", "ABC12", new Dictionary<string, XLColor>
        {
            ["XYZABC123"] = color
        });

        Assert.Equal("XYZ-ABC-123", cell.GetString());
        var highlighted = string.Concat(cell.GetRichText().Where(run => run.FontColor == color).Select(run => run.Text));
        Assert.Equal("ABC12", highlighted);
    }

    [Fact]
    public void BatchExport_MatchedOeWithoutValuesShowsNoMatchText()
    {
        using var workbook = new XLWorkbook();
        var cell = workbook.AddWorksheet("导出").Cell(1, 1);

        BatchQueryOperations.WriteMatchedOes(cell, null, null, "ABC123", new Dictionary<string, XLColor>());

        Assert.Equal("无", cell.GetString());
    }

    [Fact]
    public void BatchExport_ShowsAllCandidateOesAndColorsOnlyMatchedFragment()
    {
        using var workbook = new XLWorkbook();
        var cell = workbook.AddWorksheet("导出").Cell(1, 1);
        var color = XLColor.FromHtml("#1565C0");

        BatchQueryOperations.WriteMatchedOes(cell, "XYZ-ABC-123；OTHER-55", "XYZ-ABC-123", "ABC12",
            new Dictionary<string, XLColor> { ["XYZABC123"] = color });

        Assert.Equal("XYZ-ABC-123；OTHER-55", cell.GetString());
        var runs = cell.GetRichText().ToArray();
        Assert.Equal("ABC12", string.Concat(runs.Where(run => run.FontColor == color).Select(run => run.Text)));
        Assert.Contains(runs, run => run.Text == "OTHER-55" && run.FontColor == XLColor.Black);
    }

    [Theory]
    [InlineData("制动分泵 OE", true)]
    [InlineData("OE号码", true)]
    [InlineData("零件号", true)]
    [InlineData("分泵 FERODO号", false)]
    [InlineData("型号", false)]
    public void BatchQuery_RecognizesOnlyExplicitOeColumns(string header, bool expected)
    {
        Assert.Equal(expected, BatchQueryOperations.IsOeHeader(header));
    }

    [Fact]
    public void PasswordHash_VerifiesOnlyOriginalPassword()
    {
        var hash = PasswordHasher.Hash("Strong-password-123");
        Assert.True(PasswordHasher.Verify("Strong-password-123", hash));
        Assert.False(PasswordHasher.Verify("other-password", hash));
    }

    [Fact]
    public void ProductListColumnOrder_PersistsOnlySelectedColumnsInRequestedOrder()
    {
        var selected = ProductListColumnOrder.DistinctInOrder(["createdAt", "name", "createdAt"]);

        Assert.Equal(["createdAt", "name"], selected);
    }

    [Theory]
    [InlineData("品牌：ABC 制动", "abc", false, 1)]
    [InlineData("ABC-123 / abc 456", "ABC123/456", true, 2)]
    [InlineData("产品 ABC123 和 OE 20135", "ABC123;20135", false, 2)]
    public void SearchHighlights_FindsAllTermsAndPreservesOriginalOffsets(string text, string query, bool compact, int expectedCount)
    {
        Assert.Equal(expectedCount, SearchHighlights.Find(text, query, compact).Count);
    }

    [Fact]
    public void UpdateProtocol_AllowsHttpsAndPrivateIpHttpDownloads()
    {
        Assert.Contains("appId=product-resource-client", UpdateProtocol.BuildCheckUrl(UpdateProtocol.ClientId, "1.0.0"));
        Assert.Contains("appId=product-resource-server", UpdateProtocol.BuildCheckUrl(UpdateProtocol.ServerId, "1.0.0"));
        Assert.Equal(new Uri(UpdateProtocol.Address).Scheme, UpdateProtocol.ResolveDownload("/packages/app.exe").Scheme);
        Assert.Equal("http", UpdateProtocol.ResolveDownload("http://192.168.110.33:3000/packages/app.exe").Scheme);
        Assert.Equal("http", UpdateProtocol.ResolveDownload("http://10.1.2.3/packages/app.exe").Scheme);
        Assert.Equal("http", UpdateProtocol.ResolveDownload("http://172.20.1.5/packages/app.exe").Scheme);
        Assert.Throws<InvalidDataException>(() => UpdateProtocol.ResolveDownload("http://example.com/app.exe"));
        Assert.Throws<InvalidDataException>(() => UpdateProtocol.ResolveDownload("http://8.8.8.8/app.exe"));
    }

    [Fact]
    public void SqlConnectionString_NormalizesPastedFullWidthAddressAndEscapesPassword()
    {
        var config = new ServerConfig("db.example.com，１４３３", "ResourceDb", "svc", "p;ass=word", "http://0.0.0.0:8001", "\\\\nas\\images", "admin", "");
        var parsed = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(DatabaseFactory.ConnectionString(config));

        Assert.Equal("db.example.com,1433", parsed.DataSource);
        Assert.Equal("p;ass=word", parsed.Password);
        Assert.False(parsed.IntegratedSecurity);
    }
}
