namespace ProductResource.Contracts;

public sealed record LoginRequest(string Username, string Password);
public sealed record LoginResponse(string Token, string Role, string Username, IReadOnlyList<string>? Permissions = null, bool IsAdministrator = false, bool IsRootAdmin = false);
public sealed record ProductImageDto(long Id, string SourceType, string Location, string? OriginalName, bool IsPrimary, int SortOrder);
public sealed record ProductDto(long Id, string Sku, string Name, string? Brand, string? Category, string? Description, bool IsActive, IReadOnlyList<string> OeNumbers, IReadOnlyList<ProductImageDto> Images, IReadOnlyDictionary<string,string>? CustomFields = null, DateTime CreatedAtUtc = default, DateTime UpdatedAtUtc = default, string? CreatedByUsername = null, string? UpdatedByUsername = null, IReadOnlyDictionary<string,string>? FieldValuesById = null, IReadOnlyList<string>? CustomerNumbers = null);
public sealed record ProductPageDto(int Total, int Page, int PageSize, IReadOnlyList<ProductDto> Items);
public sealed record ProductSaveRequest(string Sku, string Name, string? Brand, string? Category, string? Description, IReadOnlyList<string>? OeNumbers, bool IsActive = true, IReadOnlyDictionary<string,string>? CustomFields = null, IReadOnlyDictionary<string,string>? FieldValuesById = null, IReadOnlyList<string>? CustomerNumbers = null);
public sealed record BatchCandidateDto(string Sku, string Name, string? Brand, string? Category, string? MatchedOe = null, long? ImageId = null, long ProductId = 0, IReadOnlyDictionary<string, string>? FieldValues = null);
public sealed record BatchResultDto(int RowNumber, string OriginalOe, string? StandardizedOe, string Status, int MatchCount, IReadOnlyList<BatchCandidateDto> Candidates, string? Error);
public sealed record BatchTaskDto(long Id, string FileName, DateTime CreatedAtUtc, int TotalRows, int UniqueMatches, int MultipleMatches, int Unmatched, int Errors);
public sealed record BatchTaskDetailDto(BatchTaskDto Task, IReadOnlyList<BatchResultDto> Results);
public sealed record BatchExportFieldDto(string Key, string Name, bool IsImage = false);
public sealed record BatchExportFieldsDto(IReadOnlyList<BatchExportFieldDto> AvailableFields, IReadOnlyList<string> SelectedFields);
public sealed record UpdateBatchExportFieldsRequest(IReadOnlyList<string> SelectedFields);
public sealed record BatchQuerySettingsDto(bool FuzzyMatchEnabled, int FuzzyMatchThreshold);
public sealed record UpdateBatchQuerySettingsRequest(bool FuzzyMatchEnabled, int FuzzyMatchThreshold);
public sealed record ImportSummaryDto(int SuccessCount, int FailureCount, IReadOnlyList<ImportErrorDto> Errors, IReadOnlyList<ImportImageWarningDto>? ImageWarnings = null);
public sealed record ImportErrorDto(int RowNumber, string Sku, string Reason);
public sealed record ImportImageWarningDto(int RowNumber, string Sku, string Reason);
public sealed record DictionaryItemDto(long Id, string Name, bool IsActive);
public sealed record UserDto(long Id, string Username, string DisplayName, string Role, long? RoleId, bool IsAdministrator, bool IsActive, IReadOnlyList<string>? Permissions = null, IReadOnlyList<string>? PersonalPermissions = null)
{
    public string RoleDisplay => Role;
    public string StatusDisplay => IsActive ? "启用" : "停用";
}
public sealed record CreateUserRequest(string Username, string DisplayName, string Password, long RoleId);
public sealed record UpdateUserRequest(string Username, string DisplayName, string? NewPassword, long RoleId);
public sealed record RoleDto(long Id, string Name, bool IsSystemRole, IReadOnlyList<string> Permissions)
{
    public string TypeDisplay => IsSystemRole ? "迁移角色" : "自定义角色";
}
public sealed record CreateRoleRequest(string Name);
public sealed record UpdateRoleRequest(string Name);
public sealed record RolePermissionsRequest(IReadOnlyList<string> Permissions);
public sealed record ProductFieldDto(long Id, string Name, string Type, bool IsActive, IReadOnlyList<DictionaryItemDto> Options, string? SystemKey = null);
public sealed record CreateProductFieldRequest(string Name, string Type);
public sealed record UpdateProductFieldRequest(string Name, bool IsActive);
public sealed record UpdateProductFieldOptionRequest(string Name, bool IsActive);
public sealed record ProductFieldValueDto(long Id, long ProductId, long FieldId, string Value);
public sealed record UserPermissionsRequest(IReadOnlyList<string> Permissions);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record ProductListColumnDto(string Key, string Name, bool IsCustom);
public sealed record ProductListSettingsDto(IReadOnlyList<ProductListColumnDto> AvailableColumns, IReadOnlyList<string> SelectedColumns);
public sealed record UpdateProductListSettingsRequest(IReadOnlyList<string> SelectedColumns);
public sealed record UpdateProductListOrderRequest(IReadOnlyList<string> OrderedColumns);
// 列宽与显示顺序分开保存，调整显示字段不会清除用户已设置的宽度。
public sealed record ProductColumnWidthsDto(IReadOnlyDictionary<string,double> Widths);
public sealed record SearchFieldSettingsDto(IReadOnlyList<string> SelectedFields);
public sealed record ProductPageSettingsDto(int SearchPageSize, int ArchivePageSize);
public sealed record UpdateProductPageSettingsRequest(int SearchPageSize, int ArchivePageSize);
public sealed record NumberRecordDto(long Id, string Number, string UserDisplayName, string Remark, DateTime CreatedAtUtc)
{
    public string LocalCreatedAt => CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
public sealed record NumberPageDto(int Total, int Page, int PageSize, IReadOnlyList<NumberRecordDto> Items);
public sealed record NumberAllocationDto(long Id, string Number, DateTime CreatedAtUtc);
public sealed record SaveNumberRequest(long Id, string Remark);
