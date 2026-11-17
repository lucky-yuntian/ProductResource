namespace ProductResource.Contracts;

public sealed record LoginRequest(string Username, string Password);
public sealed record LoginResponse(string Token, string Role, string Username, IReadOnlyList<string>? Permissions = null);
public sealed record ProductImageDto(long Id, string SourceType, string Location, string? OriginalName, bool IsPrimary, int SortOrder);
public sealed record ProductDto(long Id, string Sku, string Name, string? Brand, string? Category, string? Description, bool IsActive, IReadOnlyList<string> OeNumbers, IReadOnlyList<ProductImageDto> Images, IReadOnlyDictionary<string,string>? CustomFields = null, DateTime CreatedAtUtc = default, DateTime UpdatedAtUtc = default, string? CreatedByUsername = null, string? UpdatedByUsername = null);
public sealed record ProductPageDto(int Total, int Page, int PageSize, IReadOnlyList<ProductDto> Items);
public sealed record ProductSaveRequest(string Sku, string Name, string? Brand, string? Category, string? Description, IReadOnlyList<string>? OeNumbers, bool IsActive = true, IReadOnlyDictionary<string,string>? CustomFields = null);
public sealed record BatchCandidateDto(string Sku, string Name, string? Brand, string? Category);
public sealed record BatchResultDto(int RowNumber, string OriginalOe, string? StandardizedOe, string Status, int MatchCount, IReadOnlyList<BatchCandidateDto> Candidates, string? Error);
public sealed record BatchTaskDto(long Id, string FileName, DateTime CreatedAtUtc, int TotalRows, int UniqueMatches, int MultipleMatches, int Unmatched, int Errors);
public sealed record BatchTaskDetailDto(BatchTaskDto Task, IReadOnlyList<BatchResultDto> Results);
public sealed record ImportSummaryDto(int SuccessCount, int FailureCount, IReadOnlyList<ImportErrorDto> Errors);
public sealed record ImportErrorDto(int RowNumber, string Sku, string Reason);
public sealed record DictionaryItemDto(long Id, string Name, bool IsActive);
public sealed record UserDto(long Id, string Username, string Role, bool IsActive, IReadOnlyList<string>? Permissions = null)
{
    public string RoleDisplay => Role == "Admin" ? "管理员" : "普通员工";
    public string StatusDisplay => IsActive ? "启用" : "停用";
}
public sealed record CreateUserRequest(string Username, string Password, string Role);
public sealed record ProductFieldDto(long Id, string Name, string Type, bool IsActive, IReadOnlyList<DictionaryItemDto> Options);
public sealed record CreateProductFieldRequest(string Name, string Type);
public sealed record UpdateProductFieldRequest(string Name, bool IsActive);
public sealed record UpdateProductFieldOptionRequest(string Name, bool IsActive);
public sealed record ProductFieldValueDto(long Id, long ProductId, long FieldId, string Value);
public sealed record UserPermissionsRequest(IReadOnlyList<string> Permissions);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record ProductListColumnDto(string Key, string Name, bool IsCustom);
public sealed record ProductListSettingsDto(IReadOnlyList<ProductListColumnDto> AvailableColumns, IReadOnlyList<string> SelectedColumns);
public sealed record UpdateProductListSettingsRequest(IReadOnlyList<string> SelectedColumns);
