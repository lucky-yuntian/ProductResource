using System.Text.Json;
using ProductResource.Contracts;
using ProductResource.Server.Services;

namespace ProductResource.Tests;

public sealed class ProductFieldDeletionPolicyTests
{
    // 即使其他账号拥有管理员角色，也不能删除字段；SKU 始终受保护。
    [Theory]
    [InlineData("admin", null, true)]
    [InlineData("admin", "brand", true)]
    [InlineData("admin", "description", true)]
    [InlineData("admin", "sku", false)]
    [InlineData("admin", "SKU", false)]
    [InlineData("manager", "brand", false)]
    [InlineData("employee", null, false)]
    public void DeletionRequiresBuiltInAdminAndNonSku(string username, string? systemKey, bool expected)
    {
        Assert.Equal(expected, ProductFieldDeletionPolicy.CanDelete(username, systemKey));
    }

    // 清除历史中的品牌时保留匹配关系、SKU、OE 以及图片标识。
    [Fact]
    public void BrandDeletionRedactsAllCandidatesAndPreservesOtherData()
    {
        var candidates = new[]
        {
            new BatchCandidateDto("SKU1", "名称1", "品牌1", null, "OE-1", 10),
            new BatchCandidateDto("SKU2", "名称2", "品牌2", null, "OE-2", 20)
        };
        var redacted = ProductFieldDeletionPolicy.RedactCandidateSnapshots(JsonSerializer.Serialize(candidates), "brand");
        var result = JsonSerializer.Deserialize<BatchCandidateDto[]>(redacted)!;
        Assert.Equal(candidates.Length, result.Length);
        for (var index = 0; index < candidates.Length; index++)
            Assert.Equal(candidates[index] with { Brand = null }, result[index]);
    }

    [Fact]
    public void NameDeletionRedactsHistoricalNames()
    {
        var source = new[] { new BatchCandidateDto("SKU1", "旧名称", "品牌", null) };
        var result = ProductFieldDeletionPolicy.RedactCandidateSnapshots(JsonSerializer.Serialize(source), "name");
        Assert.Equal("", JsonSerializer.Deserialize<BatchCandidateDto[]>(result)![0].Name);
    }

    [Fact]
    public void CustomFieldDeletionLeavesSnapshotWithoutCustomFieldsUntouched()
    {
        const string source = "[]";
        Assert.Equal(source, ProductFieldDeletionPolicy.RedactCandidateSnapshots(source, null));
    }
}
