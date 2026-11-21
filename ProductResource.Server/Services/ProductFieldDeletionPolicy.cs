using System.Text.Json;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public static class ProductFieldDeletionPolicy
{
    // SKU 是所有产品必需的标识字段，其他字段由接口按模块权限授权删除。
    public static bool CanDelete(string username, string? systemKey, bool isUsed, bool hasModuleDeletePermission, bool hasDeleteUsedPermission) =>
        !string.Equals(systemKey, "sku", StringComparison.OrdinalIgnoreCase) &&
        (username.Equals("admin", StringComparison.OrdinalIgnoreCase) ||
         hasModuleDeletePermission && (!isUsed || hasDeleteUsedPermission));

    // 历史候选快照会用于后续导出，删除系统字段时同步清空快照内对应值。
    public static string RedactCandidateSnapshots(string json, string? systemKey, long fieldId = 0)
    {
        if (systemKey is not ("brand" or "name") && fieldId <= 0) return json;
        var candidates = JsonSerializer.Deserialize<List<BatchCandidateDto>>(json) ?? [];
        var redacted = candidates.Select(candidate =>
        {
            var fieldValues = candidate.FieldValues is null
                ? null
                : candidate.FieldValues.Where(value => value.Key != fieldId.ToString()).ToDictionary(value => value.Key, value => value.Value);
            return candidate with
            {
                Brand = systemKey == "brand" ? null : candidate.Brand,
                Name = systemKey == "name" ? string.Empty : candidate.Name,
                FieldValues = fieldValues
            };
        }).ToArray();
        return JsonSerializer.Serialize(redacted);
    }
}
