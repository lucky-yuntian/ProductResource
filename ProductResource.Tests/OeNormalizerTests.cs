using ProductResource.Server.Services;
using ProductResource.Server;
using ProductResource.Contracts;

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
    public void UpdateProtocol_UsesIndependentApplicationIdsAndHttps()
    {
        Assert.Contains("appId=product-resource-client", UpdateProtocol.BuildCheckUrl(UpdateProtocol.ClientId, "1.0.0"));
        Assert.Contains("appId=product-resource-server", UpdateProtocol.BuildCheckUrl(UpdateProtocol.ServerId, "1.0.0"));
        Assert.Equal("https", UpdateProtocol.ResolveDownload("/packages/app.exe").Scheme);
        Assert.Throws<InvalidDataException>(() => UpdateProtocol.ResolveDownload("http://example.com/app.exe"));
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
