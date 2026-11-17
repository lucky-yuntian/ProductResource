namespace ProductResource.Contracts;

public sealed record LoginRequest(string Username, string Password);
public sealed record LoginResponse(string Token, string Role, string Username);
public sealed record ProductImageDto(long Id, string SourceType, string Location, string? OriginalName, bool IsPrimary, int SortOrder);
public sealed record ProductDto(long Id, string Sku, string Name, string? Brand, string? Category, string? Description, bool IsActive, IReadOnlyList<string> OeNumbers, IReadOnlyList<ProductImageDto> Images);
public sealed record ProductPageDto(int Total, int Page, int PageSize, IReadOnlyList<ProductDto> Items);
public sealed record ProductSaveRequest(string Sku, string Name, string? Brand, string? Category, string? Description, IReadOnlyList<string>? OeNumbers, bool IsActive = true);
public sealed record BatchCandidateDto(string Sku, string Name, string? Brand, string? Category);
public sealed record BatchResultDto(int RowNumber, string OriginalOe, string? StandardizedOe, string Status, int MatchCount, IReadOnlyList<BatchCandidateDto> Candidates, string? Error);
public sealed record BatchTaskDto(long Id, string FileName, DateTime CreatedAtUtc, int TotalRows, int UniqueMatches, int MultipleMatches, int Unmatched, int Errors);
public sealed record BatchTaskDetailDto(BatchTaskDto Task, IReadOnlyList<BatchResultDto> Results);
public sealed record ImportSummaryDto(int SuccessCount, int FailureCount, IReadOnlyList<ImportErrorDto> Errors);
public sealed record ImportErrorDto(int RowNumber, string Sku, string Reason);
public sealed record DictionaryItemDto(long Id, string Name, bool IsActive);
public sealed record UserDto(long Id, string Username, string Role, bool IsActive);
public sealed record CreateUserRequest(string Username, string Password, string Role);
