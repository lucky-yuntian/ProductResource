using System.Text.Json;
using ProductResource.Contracts;
using ProductResource.Server.Services;

namespace ProductResource.Tests;

public sealed class ProductFieldDeletionPolicyTests
{
    // 删除需要模块权限或内置 admin，SKU 始终受保护。
    [Theory]
    [InlineData("admin", null, true, false, false, true)]
    [InlineData("admin", "brand", true, false, false, true)]
    [InlineData("manager", "brand", false, true, false, true)]
    [InlineData("manager", "brand", true, true, false, false)]
    [InlineData("manager", "brand", true, true, true, true)]
    [InlineData("employee", null, false, false, false, false)]
    [InlineData("admin", "sku", true, true, true, false)]
    [InlineData("manager", "sku", false, true, true, false)]
    public void DeletionRequiresModulePermissionAndUsedFieldPermission(string username, string? systemKey, bool isUsed, bool hasDeletePermission, bool hasDeleteUsedPermission, bool expected)
    {
        Assert.Equal(expected, ProductFieldDeletionPolicy.CanDelete(username, systemKey, isUsed, hasDeletePermission, hasDeleteUsedPermission));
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
