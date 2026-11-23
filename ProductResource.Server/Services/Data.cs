using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public static class MilestoneProgressCalculator
{
 // 以服务端当地业务日期计算阶段进度，并给出供客户端显示的状态代码。
 public static (int? Percent,string Status) Calculate(DateOnly? start,DateOnly? due,DateOnly? completed,bool isCompleted,bool isBlocked,DateOnly today)
 {
  if(isCompleted)return(100,"Completed");if(isBlocked)return(start.HasValue&&due.HasValue?(CalculatePercent(start.Value,due.Value,today),"Blocked"):(null,"Blocked"));
  if(!start.HasValue||!due.HasValue)return(null,"Pending");if(due.Value<start.Value)return(null,"Pending");if(today<start.Value)return(0,"Pending");
  var percent=CalculatePercent(start.Value,due.Value,today);if(today>due.Value)return(99,"Delayed");return(percent,"InProgress");
 }
 private static int CalculatePercent(DateOnly start,DateOnly due,DateOnly today){if(due==start)return today<=start?0:99;var raw=(today.DayNumber-start.DayNumber)/(double)(due.DayNumber-start.DayNumber)*100;return Math.Clamp((int)Math.Round(raw,MidpointRounding.AwayFromZero),0,99);}

 // 总进度按阶段数平均，缺日期的未开始阶段按 0% 计入。
 public static int? Aggregate(IEnumerable<int?> stageProgress)
 {
  var values=stageProgress.ToArray();
  return values.Length==0?null:(int)Math.Round(values.Average(value=>value??0),MidpointRounding.AwayFromZero);
 }
}

public sealed class ProductEntity { public long Id { get; set; } public string Sku { get; set; } = ""; public string Name { get; set; } = ""; public long? BrandId { get; set; } public BrandEntity? Brand { get; set; } public long? CategoryId { get; set; } public CategoryEntity? Category { get; set; } public string? Description { get; set; } public bool IsActive { get; set; } = true; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow; public string? CreatedByUsername { get; set; } public string? UpdatedByUsername { get; set; } public List<ProductOeEntity> Oes { get; set; } = []; public List<ProductImageEntity> Images { get; set; } = []; public List<ProductFieldValueEntity> FieldValues { get; set; } = []; public List<ProductCustomerNumberEntity> CustomerNumbers { get; set; } = []; }
public sealed class OeEntity { public long Id { get; set; } public string StandardValue { get; set; } = ""; public string MatchKey { get; set; } = ""; public List<ProductOeEntity> Products { get; set; } = []; }
public sealed class ProductOeEntity { public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public long OeId { get; set; } public OeEntity Oe { get; set; } = null!; public string OriginalValue { get; set; } = ""; }
public sealed class ProductImageEntity { public long Id { get; set; } public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public string SourceType { get; set; } = "Nas"; public string Location { get; set; } = ""; public string? OriginalName { get; set; } public string? ContentType { get; set; } public long? FileSize { get; set; } public bool IsPrimary { get; set; } public int SortOrder { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; }
public sealed class BrandEntity { public long Id { get; set; } public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class CategoryEntity { public long Id { get; set; } public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class ProductFieldEntity { public long Id { get; set; } public string Name { get; set; } = ""; public string Type { get; set; } = "Text"; public string? SystemKey { get; set; } public bool IsActive { get; set; } = true; public List<ProductFieldOptionEntity> Options { get; set; } = []; }
public sealed class ProductFieldOptionEntity { public long Id { get; set; } public long FieldId { get; set; } public ProductFieldEntity Field { get; set; } = null!; public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class ProductFieldValueEntity { public long Id { get; set; } public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public long FieldId { get; set; } public ProductFieldEntity Field { get; set; } = null!; public string Value { get; set; } = ""; }
// 开发资料使用独立记录、字段和值表，确保不会进入产品搜索和 OE 查询。
public sealed class DevelopmentRecordEntity { public long Id { get; set; } public string Sku { get; set; } = ""; public bool IsActive { get; set; } = true; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow; public string? CreatedByUsername { get; set; } public string? UpdatedByUsername { get; set; } public List<DevelopmentFieldValueEntity> FieldValues { get; set; } = []; public List<DevelopmentImageEntity> Images { get; set; } = []; }
public sealed class DevelopmentFieldEntity { public long Id { get; set; } public string Name { get; set; } = ""; public string Type { get; set; } = "Text"; public string GroupName { get; set; } = ""; public bool IsActive { get; set; } = true; public List<DevelopmentFieldOptionEntity> Options { get; set; } = []; public List<DevelopmentMilestoneStageEntity> MilestoneStages { get; set; } = []; }
public sealed class DevelopmentFieldOptionEntity { public long Id { get; set; } public long FieldId { get; set; } public DevelopmentFieldEntity Field { get; set; } = null!; public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class DevelopmentFieldValueEntity { public long Id { get; set; } public long RecordId { get; set; } public DevelopmentRecordEntity Record { get; set; } = null!; public long FieldId { get; set; } public DevelopmentFieldEntity Field { get; set; } = null!; public string Value { get; set; } = ""; }
// 字段绑定单独保存，使空阶段模板也能被开发档案选中。
public sealed class DevelopmentRecordMilestoneBindingEntity { public long Id { get; set; } public long RecordId { get; set; } public DevelopmentRecordEntity Record { get; set; } = null!; public long FieldId { get; set; } public DevelopmentFieldEntity Field { get; set; } = null!; public bool IsHidden { get; set; } }
public sealed class DevelopmentMilestoneStageEntity { public long Id { get; set; } public long FieldId { get; set; } public DevelopmentFieldEntity Field { get; set; } = null!; public string Name { get; set; } = ""; public int SortOrder { get; set; } public bool IsActive { get; set; } = true; public List<DevelopmentMilestoneStageProgressEntity> Progress { get; set; } = []; }
public sealed class DevelopmentMilestoneStageProgressEntity { public long Id { get; set; } public long RecordId { get; set; } public DevelopmentRecordEntity Record { get; set; } = null!; public long StageTemplateId { get; set; } public DevelopmentMilestoneStageEntity StageTemplate { get; set; } = null!; public string StageName { get; set; } = ""; public int SortOrder { get; set; } public string? Owner { get; set; } public string? Remark { get; set; } public DateOnly? StartDate { get; set; } public DateOnly? DueDate { get; set; } public DateOnly? CompletedDate { get; set; } public bool IsCompleted { get; set; } public bool IsBlocked { get; set; } public bool IsHidden { get; set; } }
public sealed class DevelopmentImageEntity { public long Id { get; set; } public long RecordId { get; set; } public DevelopmentRecordEntity Record { get; set; } = null!; public string SourceType { get; set; } = "Nas"; public string Location { get; set; } = ""; public string? OriginalName { get; set; } public string? ContentType { get; set; } public long? FileSize { get; set; } public bool IsPrimary { get; set; } public int SortOrder { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; }
public sealed class RoleEntity { public long Id { get; set; } public string Name { get; set; } = ""; public string PermissionsJson { get; set; } = "[]"; public bool IsSystemRole { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public List<UserEntity> Users { get; set; } = []; }
public sealed class UserEntity { public long Id { get; set; } public string Username { get; set; } = ""; public string DisplayName { get; set; } = ""; public string PasswordHash { get; set; } = ""; public string Role { get; set; } = "Employee"; public long? RoleId { get; set; } public RoleEntity? AssignedRole { get; set; } public bool IsAdministrator { get; set; } public bool IsActive { get; set; } = true; public string PermissionsJson { get; set; } = "[\"productSearch.view\"]"; public string ProductListWidthsJson { get; set; } = "{}"; public string ProductListColumnsJson { get; set; } = "[]"; public string DevelopmentListWidthsJson { get; set; } = "{}"; public string DevelopmentListColumnsJson { get; set; } = "[]"; public string SearchFieldsJson { get; set; } = "null"; public int SearchPageSize { get; set; } = 20; public int ArchivePageSize { get; set; } = 20; public bool BatchFuzzyMatchEnabled { get; set; } public int BatchFuzzyMatchThreshold { get; set; } = 95; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; }
public sealed class BatchTaskEntity { public long Id { get; set; } public long UserId { get; set; } public UserEntity User { get; set; } = null!; public string FileName { get; set; } = ""; public byte[]? SourceWorkbook { get; set; } public int TotalRows { get; set; } public int UniqueMatches { get; set; } public int MultipleMatches { get; set; } public int Unmatched { get; set; } public int Errors { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public List<BatchResultEntity> Results { get; set; } = []; }
public sealed class BatchResultEntity { public long Id { get; set; } public long TaskId { get; set; } public BatchTaskEntity Task { get; set; } = null!; public int RowNumber { get; set; } public string OriginalOe { get; set; } = ""; public string? StandardizedOe { get; set; } public string Status { get; set; } = "Unmatched"; public int MatchCount { get; set; } public string CandidatesJson { get; set; } = "[]"; public string? Error { get; set; } public string? SourceSheetName { get; set; } public int? SourceRowNumber { get; set; } public int? SourceColumnNumber { get; set; } }
public sealed class CustomerNumberEntity { public long Id { get; set; } public string StandardValue { get; set; } = ""; public string MatchKey { get; set; } = ""; public List<ProductCustomerNumberEntity> Products { get; set; } = []; }
public sealed class ProductCustomerNumberEntity { public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public long CustomerNumberId { get; set; } public CustomerNumberEntity CustomerNumber { get; set; } = null!; public string OriginalValue { get; set; } = ""; }
public sealed class NumberRecordEntity { public long Id { get; set; } public string Number { get; set; } = ""; public string DateKey { get; set; } = ""; public int Sequence { get; set; } public long UserId { get; set; } public UserEntity User { get; set; } = null!; public string UserDisplayName { get; set; } = ""; public string Remark { get; set; } = ""; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public bool IsSaved { get; set; } }
public sealed class ApplicationSettingEntity { public string Key { get; set; } = ""; public string Value { get; set; } = ""; }
public sealed class OperationLogEntity { public long Id { get; set; } public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow; public long? UserId { get; set; } public string Username { get; set; } = ""; public string DisplayName { get; set; } = ""; public string? IpAddress { get; set; } public string Module { get; set; } = ""; public string ActionType { get; set; } = ""; public string ObjectType { get; set; } = ""; public string? ObjectId { get; set; } public string? ObjectName { get; set; } public string Summary { get; set; } = ""; public string? BeforeJson { get; set; } public string? AfterJson { get; set; } }

public sealed record OperationAuditActor(long UserId, string DisplayName, string? IpAddress)
{
 public string? Username { get; set; }
}

// HTTP 请求中的操作者只在当前异步流程内传递，不信任代理转发的客户端 IP。
public static class OperationAuditScope
{
 private static readonly AsyncLocal<OperationAuditActor?> CurrentActor=new();
 private static readonly AsyncLocal<int> SuppressionDepth=new();
 public static OperationAuditActor? Current=>CurrentActor.Value;
 public static bool IsSuppressed=>SuppressionDepth.Value>0;
 public static IDisposable Begin(OperationAuditActor actor){var previous=CurrentActor.Value;CurrentActor.Value=actor;return new Restore(previous);}
 // 手工汇总档案日志时，避免把同一业务操作拆成多条实体日志。
 public static IDisposable Suppress(){SuppressionDepth.Value++;return new RestoreSuppression();}
 private sealed class Restore(OperationAuditActor? previous):IDisposable{public void Dispose()=>CurrentActor.Value=previous;}
 private sealed class RestoreSuppression:IDisposable{private bool _disposed;public void Dispose(){if(_disposed)return;SuppressionDepth.Value=Math.Max(0,SuppressionDepth.Value-1);_disposed=true;}}
}

public sealed class ResourceDb(DbContextOptions<ResourceDb> options) : DbContext(options)
{
 public DbSet<ProductEntity> Products => Set<ProductEntity>(); public DbSet<OeEntity> Oes => Set<OeEntity>(); public DbSet<ProductOeEntity> ProductOes => Set<ProductOeEntity>(); public DbSet<ProductImageEntity> Images => Set<ProductImageEntity>(); public DbSet<BrandEntity> Brands => Set<BrandEntity>(); public DbSet<CategoryEntity> Categories => Set<CategoryEntity>(); public DbSet<ProductFieldEntity> ProductFields => Set<ProductFieldEntity>(); public DbSet<ProductFieldOptionEntity> ProductFieldOptions => Set<ProductFieldOptionEntity>(); public DbSet<ProductFieldValueEntity> ProductFieldValues => Set<ProductFieldValueEntity>(); public DbSet<DevelopmentRecordEntity> DevelopmentRecords => Set<DevelopmentRecordEntity>(); public DbSet<DevelopmentFieldEntity> DevelopmentFields => Set<DevelopmentFieldEntity>(); public DbSet<DevelopmentFieldOptionEntity> DevelopmentFieldOptions => Set<DevelopmentFieldOptionEntity>(); public DbSet<DevelopmentFieldValueEntity> DevelopmentFieldValues => Set<DevelopmentFieldValueEntity>(); public DbSet<DevelopmentRecordMilestoneBindingEntity> DevelopmentMilestoneBindings => Set<DevelopmentRecordMilestoneBindingEntity>(); public DbSet<DevelopmentMilestoneStageEntity> DevelopmentMilestoneStages => Set<DevelopmentMilestoneStageEntity>(); public DbSet<DevelopmentMilestoneStageProgressEntity> DevelopmentMilestoneProgress => Set<DevelopmentMilestoneStageProgressEntity>(); public DbSet<DevelopmentImageEntity> DevelopmentImages => Set<DevelopmentImageEntity>(); public DbSet<CustomerNumberEntity> CustomerNumbers => Set<CustomerNumberEntity>(); public DbSet<ProductCustomerNumberEntity> ProductCustomerNumbers => Set<ProductCustomerNumberEntity>(); public DbSet<NumberRecordEntity> NumberRecords => Set<NumberRecordEntity>(); public DbSet<RoleEntity> Roles => Set<RoleEntity>(); public DbSet<UserEntity> Users => Set<UserEntity>(); public DbSet<BatchTaskEntity> BatchTasks => Set<BatchTaskEntity>(); public DbSet<BatchResultEntity> BatchResults => Set<BatchResultEntity>(); public DbSet<ApplicationSettingEntity> ApplicationSettings => Set<ApplicationSettingEntity>(); public DbSet<OperationLogEntity> OperationLogs=>Set<OperationLogEntity>();
 protected override void OnModelCreating(ModelBuilder b)
 {
  b.Entity<ProductEntity>().ToTable("Products").HasIndex(x=>x.Sku).IsUnique().HasFilter("[Sku] <> N''"); b.Entity<ProductEntity>().HasIndex(x=>x.Name); b.Entity<ProductEntity>().Property(x=>x.Sku).HasMaxLength(64); b.Entity<ProductEntity>().Property(x=>x.Name).HasMaxLength(200); b.Entity<ProductEntity>().Property(x=>x.Description).HasColumnType("nvarchar(max)");
  b.Entity<OeEntity>().ToTable("OECodes").HasIndex(x=>x.MatchKey).IsUnique(); b.Entity<OeEntity>().Property(x=>x.StandardValue).HasMaxLength(100); b.Entity<OeEntity>().Property(x=>x.MatchKey).HasMaxLength(100);
  b.Entity<ProductOeEntity>().ToTable("ProductOECodes").HasKey(x=>new{x.ProductId,x.OeId}); b.Entity<ProductOeEntity>().HasIndex(x=>x.OeId); b.Entity<ProductOeEntity>().Property(x=>x.OriginalValue).HasMaxLength(100);
  b.Entity<ProductImageEntity>().ToTable("ProductImages").HasIndex(x=>x.ProductId); b.Entity<ProductImageEntity>().Property(x=>x.Location).HasMaxLength(1000);
  b.Entity<BrandEntity>().ToTable("Brands").HasIndex(x=>x.Name).IsUnique(); b.Entity<CategoryEntity>().ToTable("Categories").HasIndex(x=>x.Name).IsUnique();
  b.Entity<ProductFieldEntity>().ToTable("ProductFields").HasIndex(x=>x.Name).IsUnique(); b.Entity<ProductFieldEntity>().Property(x=>x.Name).HasMaxLength(100); b.Entity<ProductFieldEntity>().Property(x=>x.Type).HasMaxLength(20); b.Entity<ProductFieldEntity>().Property(x=>x.SystemKey).HasMaxLength(50);
  b.Entity<ProductFieldOptionEntity>().ToTable("ProductFieldOptions").HasIndex(x=>new{x.FieldId,x.Name}).IsUnique(); b.Entity<ProductFieldOptionEntity>().Property(x=>x.Name).HasMaxLength(200);
  b.Entity<ProductFieldValueEntity>().ToTable("ProductFieldValues").HasIndex(x=>new{x.ProductId,x.FieldId}).IsUnique(); b.Entity<ProductFieldValueEntity>().Property(x=>x.Value).HasMaxLength(2000);
  b.Entity<DevelopmentRecordEntity>().ToTable("DevelopmentRecords").HasIndex(x=>x.Sku).IsUnique().HasFilter("[Sku] <> N''"); b.Entity<DevelopmentRecordEntity>().Property(x=>x.Sku).HasMaxLength(64); b.Entity<DevelopmentRecordEntity>().HasIndex(x=>x.IsActive);
  b.Entity<DevelopmentFieldEntity>().ToTable("DevelopmentFields").HasIndex(x=>x.Name).IsUnique(); b.Entity<DevelopmentFieldEntity>().Property(x=>x.Name).HasMaxLength(100); b.Entity<DevelopmentFieldEntity>().Property(x=>x.Type).HasMaxLength(20); b.Entity<DevelopmentFieldEntity>().Property(x=>x.GroupName).HasMaxLength(100);
  b.Entity<DevelopmentFieldOptionEntity>().ToTable("DevelopmentFieldOptions").HasIndex(x=>new{x.FieldId,x.Name}).IsUnique(); b.Entity<DevelopmentFieldOptionEntity>().Property(x=>x.Name).HasMaxLength(200);
  b.Entity<DevelopmentFieldValueEntity>().ToTable("DevelopmentFieldValues").HasIndex(x=>new{x.RecordId,x.FieldId}).IsUnique(); b.Entity<DevelopmentFieldValueEntity>().Property(x=>x.Value).HasMaxLength(2000);
  b.Entity<DevelopmentRecordMilestoneBindingEntity>().ToTable("DevelopmentRecordMilestoneBindings").HasIndex(x=>new{x.RecordId,x.FieldId}).IsUnique(); b.Entity<DevelopmentRecordMilestoneBindingEntity>().HasOne(x=>x.Field).WithMany().HasForeignKey(x=>x.FieldId).OnDelete(DeleteBehavior.Restrict);
  b.Entity<DevelopmentMilestoneStageEntity>().ToTable("DevelopmentMilestoneStages").HasIndex(x=>new{x.FieldId,x.Name}).IsUnique(); b.Entity<DevelopmentMilestoneStageEntity>().Property(x=>x.Name).HasMaxLength(200); b.Entity<DevelopmentMilestoneStageEntity>().HasIndex(x=>new{x.FieldId,x.SortOrder});
  b.Entity<DevelopmentMilestoneStageProgressEntity>().ToTable("DevelopmentMilestoneProgress").HasIndex(x=>new{x.RecordId,x.StageTemplateId}).IsUnique(); b.Entity<DevelopmentMilestoneStageProgressEntity>().Property(x=>x.Owner).HasMaxLength(200); b.Entity<DevelopmentMilestoneStageProgressEntity>().Property(x=>x.Remark).HasMaxLength(2000); b.Entity<DevelopmentMilestoneStageProgressEntity>().Property(x=>x.StageName).HasMaxLength(200); b.Entity<DevelopmentMilestoneStageProgressEntity>().HasOne(x=>x.StageTemplate).WithMany(x=>x.Progress).HasForeignKey(x=>x.StageTemplateId).OnDelete(DeleteBehavior.Restrict);
  b.Entity<DevelopmentImageEntity>().ToTable("DevelopmentImages").HasIndex(x=>x.RecordId); b.Entity<DevelopmentImageEntity>().Property(x=>x.Location).HasMaxLength(1000); b.Entity<DevelopmentImageEntity>().Property(x=>x.OriginalName).HasMaxLength(255); b.Entity<DevelopmentImageEntity>().Property(x=>x.ContentType).HasMaxLength(100);
  b.Entity<CustomerNumberEntity>().ToTable("CustomerNumbers").HasIndex(x=>x.MatchKey).IsUnique(); b.Entity<CustomerNumberEntity>().Property(x=>x.StandardValue).HasMaxLength(100); b.Entity<CustomerNumberEntity>().Property(x=>x.MatchKey).HasMaxLength(100);
  b.Entity<ProductCustomerNumberEntity>().ToTable("ProductCustomerNumbers").HasKey(x=>new{x.ProductId,x.CustomerNumberId}); b.Entity<ProductCustomerNumberEntity>().HasIndex(x=>x.CustomerNumberId); b.Entity<ProductCustomerNumberEntity>().Property(x=>x.OriginalValue).HasMaxLength(100);
  b.Entity<NumberRecordEntity>().ToTable("NumberRecords").HasIndex(x=>x.Number).IsUnique(); b.Entity<NumberRecordEntity>().HasIndex(x=>new{x.DateKey,x.Sequence}).IsUnique(); b.Entity<NumberRecordEntity>().Property(x=>x.Number).HasMaxLength(20); b.Entity<NumberRecordEntity>().Property(x=>x.DateKey).HasMaxLength(6).IsFixedLength(); b.Entity<NumberRecordEntity>().Property(x=>x.UserDisplayName).HasMaxLength(200); b.Entity<NumberRecordEntity>().Property(x=>x.Remark).HasMaxLength(1000); b.Entity<NumberRecordEntity>().HasOne(x=>x.User).WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Restrict);
  b.Entity<ProductEntity>().Property(x=>x.CreatedByUsername).HasMaxLength(100); b.Entity<ProductEntity>().Property(x=>x.UpdatedByUsername).HasMaxLength(100);
 b.Entity<RoleEntity>().ToTable("Roles").HasIndex(x=>x.Name).IsUnique(); b.Entity<RoleEntity>().Property(x=>x.PermissionsJson).HasMaxLength(2000); b.Entity<RoleEntity>().Property(x=>x.Name).HasMaxLength(100);
 b.Entity<ApplicationSettingEntity>().ToTable("ApplicationSettings").HasKey(x=>x.Key); b.Entity<ApplicationSettingEntity>().Property(x=>x.Key).HasMaxLength(100);
  b.Entity<OperationLogEntity>().ToTable("OperationLogs").HasIndex(x=>x.OccurredAtUtc);b.Entity<OperationLogEntity>().HasIndex(x=>new{x.Module,x.ActionType,x.OccurredAtUtc});b.Entity<OperationLogEntity>().Property(x=>x.Username).HasMaxLength(100);b.Entity<OperationLogEntity>().Property(x=>x.DisplayName).HasMaxLength(200);b.Entity<OperationLogEntity>().Property(x=>x.IpAddress).HasMaxLength(64);b.Entity<OperationLogEntity>().Property(x=>x.Module).HasMaxLength(100);b.Entity<OperationLogEntity>().Property(x=>x.ActionType).HasMaxLength(50);b.Entity<OperationLogEntity>().Property(x=>x.ObjectType).HasMaxLength(100);b.Entity<OperationLogEntity>().Property(x=>x.ObjectId).HasMaxLength(200);b.Entity<OperationLogEntity>().Property(x=>x.ObjectName).HasMaxLength(500);b.Entity<OperationLogEntity>().Property(x=>x.Summary).HasMaxLength(1000);b.Entity<OperationLogEntity>().Property(x=>x.BeforeJson).HasColumnType("nvarchar(max)");b.Entity<OperationLogEntity>().Property(x=>x.AfterJson).HasColumnType("nvarchar(max)");
  b.Entity<UserEntity>().ToTable("Users").HasIndex(x=>x.Username).IsUnique(); b.Entity<UserEntity>().Property(x=>x.Username).HasMaxLength(100); b.Entity<UserEntity>().Property(x=>x.DisplayName).HasMaxLength(200); b.Entity<UserEntity>().Property(x=>x.Role).HasMaxLength(100); b.Entity<UserEntity>().Property(x=>x.PermissionsJson).HasMaxLength(2000); b.Entity<UserEntity>().Property(x=>x.ProductListColumnsJson).HasMaxLength(4000); b.Entity<UserEntity>().Property(x=>x.DevelopmentListColumnsJson).HasMaxLength(4000); b.Entity<UserEntity>().Property(x=>x.BatchFuzzyMatchThreshold).HasDefaultValue(95); b.Entity<UserEntity>().HasOne(x=>x.AssignedRole).WithMany(x=>x.Users).HasForeignKey(x=>x.RoleId).OnDelete(DeleteBehavior.Restrict); b.Entity<BatchTaskEntity>().ToTable("BatchQueryTasks").HasIndex(x=>x.CreatedAtUtc); b.Entity<BatchTaskEntity>().Property(x=>x.SourceWorkbook).HasColumnType("varbinary(max)"); b.Entity<BatchResultEntity>().ToTable("BatchQueryResults").HasIndex(x=>new{x.TaskId,x.RowNumber}).IsUnique(); b.Entity<BatchResultEntity>().Property(x=>x.SourceSheetName).HasMaxLength(128);
 }

 public override Task<int> SaveChangesAsync(CancellationToken cancellationToken=default)=>SaveChangesAsync(true,cancellationToken);
 public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,CancellationToken cancellationToken=default)
 {
   if(OperationAuditScope.IsSuppressed)return await base.SaveChangesAsync(acceptAllChangesOnSuccess,cancellationToken);
  var actor=OperationAuditScope.Current;var changed=ChangeTracker.Entries().Where(entry=>entry.Entity is not OperationLogEntity&&entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
  if(actor is null||changed.Length==0)return await base.SaveChangesAsync(acceptAllChangesOnSuccess,cancellationToken);
  if(string.IsNullOrWhiteSpace(actor.Username))actor.Username=await Users.AsNoTracking().Where(user=>user.Id==actor.UserId).Select(user=>user.Username).FirstOrDefaultAsync(cancellationToken)??"";
  var snapshots=changed.Select(entry=>new AuditSnapshot(entry,entry.State,entry.State==EntityState.Added?null:AuditValues(entry,true),entry.State==EntityState.Deleted?null:AuditValues(entry,false))).ToArray();
  var ownsTransaction=Database.IsRelational()&&Database.CurrentTransaction is null;await using var transaction=ownsTransaction?await Database.BeginTransactionAsync(cancellationToken):null;
  try
  {
   var result=await base.SaveChangesAsync(acceptAllChangesOnSuccess,cancellationToken);
   var logs=snapshots.Select(snapshot=>CreateAuditLog(snapshot,actor)).Where(log=>log is not null).Cast<OperationLogEntity>().ToArray();
   if(logs.Length>0){OperationLogs.AddRange(logs);await base.SaveChangesAsync(cancellationToken);}
   if(transaction is not null)await transaction.CommitAsync(cancellationToken);
   return result;
  }
  catch{if(transaction is not null)await transaction.RollbackAsync(cancellationToken);throw;}
 }

 private sealed record AuditSnapshot(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry,EntityState State,Dictionary<string,object?>? Before,Dictionary<string,object?>? After);
 private static Dictionary<string,object?> AuditValues(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry,bool original)
 {
  var values=new Dictionary<string,object?>(StringComparer.Ordinal);foreach(var property in entry.Properties){var name=property.Metadata.Name;if(IsSensitive(name)||property.Metadata.ClrType==typeof(byte[]))continue;if(entry.State==EntityState.Modified&&!property.IsModified)continue;var value=original?property.OriginalValue:property.CurrentValue;if(value is DateTime date)value=date.ToUniversalTime();values[name]=value;}
  return values;
 }
 private static bool IsSensitive(string name)=>name.Contains("password",StringComparison.OrdinalIgnoreCase)||name.Contains("token",StringComparison.OrdinalIgnoreCase)||name.Contains("secret",StringComparison.OrdinalIgnoreCase)||name.Contains("credential",StringComparison.OrdinalIgnoreCase)||name.Contains("hash",StringComparison.OrdinalIgnoreCase);
 private static OperationLogEntity? CreateAuditLog(AuditSnapshot snapshot,OperationAuditActor actor)
 {
  var type=snapshot.Entry.Metadata.ClrType;if(type==typeof(OperationLogEntity))return null;var module=type.Name switch{nameof(ProductEntity) or nameof(ProductFieldEntity) or nameof(ProductFieldOptionEntity) or nameof(ProductFieldValueEntity) or nameof(ProductImageEntity) or nameof(OeEntity) or nameof(ProductOeEntity) or nameof(CustomerNumberEntity) or nameof(ProductCustomerNumberEntity) or nameof(BrandEntity) or nameof(CategoryEntity)=>"产品资料",nameof(DevelopmentRecordEntity) or nameof(DevelopmentFieldEntity) or nameof(DevelopmentFieldOptionEntity) or nameof(DevelopmentFieldValueEntity) or nameof(DevelopmentRecordMilestoneBindingEntity) or nameof(DevelopmentMilestoneStageEntity) or nameof(DevelopmentMilestoneStageProgressEntity) or nameof(DevelopmentImageEntity)=>"开发资料",nameof(UserEntity) or nameof(RoleEntity)=>"用户管理",nameof(BatchTaskEntity) or nameof(BatchResultEntity)=>"批量查询",nameof(NumberRecordEntity)=>"取号器",nameof(ApplicationSettingEntity)=>"系统设置",_=>"系统"};
   var key=snapshot.Entry.Properties.FirstOrDefault(property=>property.Metadata.IsPrimaryKey());var objectId=key is null?null:Convert.ToString(key.CurrentValue??key.OriginalValue,System.Globalization.CultureInfo.InvariantCulture);var source=snapshot.State==EntityState.Added?AuditValues(snapshot.Entry,false):snapshot.After??snapshot.Before??new();var before=snapshot.Before;var after=snapshot.State==EntityState.Added?source:snapshot.After;var objectName=new[]{"Name","Sku","Number","Username","StandardValue","StageName","Key"}.Select(name=>source.GetValueOrDefault(name)).FirstOrDefault(value=>value is string text&&!string.IsNullOrWhiteSpace(text)) as string;if(type==typeof(ApplicationSettingEntity)&&Equals(source.GetValueOrDefault("Key"),"DevelopmentSkuLabel"))module="开发资料";
   var passwordChanged=snapshot.State==EntityState.Modified&&snapshot.Entry.Properties.Any(property=>property.IsModified&&property.Metadata.Name.Contains("password",StringComparison.OrdinalIgnoreCase));var action=passwordChanged?"密码修改":snapshot.State switch{EntityState.Added=>"新增",EntityState.Modified=>"修改",EntityState.Deleted=>"删除",_=>"操作"};var verb=action switch{"新增"=>"新增了","修改"=>"修改了","删除"=>"删除了",_=>""};var display=string.IsNullOrWhiteSpace(actor.DisplayName)?actor.Username??"未知用户":actor.DisplayName;var summary=passwordChanged?$"{display} 修改了密码":$"{display} {verb}{type.Name}{(string.IsNullOrWhiteSpace(objectName)?"":"："+objectName)}";
   // 图片接口独立提交，使用产品导航把图片操作也关联到内部 SKU。
   if(snapshot.Entry.Entity is ProductImageEntity image){var imageName=string.IsNullOrWhiteSpace(image.OriginalName)?"图片":image.OriginalName;objectName=image.Product?.Sku??$"产品 #{image.ProductId}";summary=$"{display} {verb}产品档案「{objectName}」的图片「{imageName}」";var imageValue=new Dictionary<string,object?>{{"图片",imageName}};before=snapshot.State==EntityState.Added?null:imageValue;after=snapshot.State==EntityState.Deleted?null:imageValue;}
  return new OperationLogEntity{OccurredAtUtc=DateTime.UtcNow,UserId=actor.UserId,Username=actor.Username??"",DisplayName=display,IpAddress=actor.IpAddress,Module=module,ActionType=action,ObjectType=type.Name,ObjectId=objectId,ObjectName=objectName,Summary=summary,BeforeJson=before is null?null:JsonSerializer.Serialize(before),AfterJson=after is null?null:JsonSerializer.Serialize(after)};
 }
}

public static class OeQueryParser
{
 // 按用户粘贴清单时常用的分隔符拆分编号，保留 OE 内部的空格和连字符供标准化处理。
 public static string[] Split(string? value) => string.IsNullOrWhiteSpace(value)
  ? []
  : System.Text.RegularExpressions.Regex.Split(value, @"[/\\;；、,，\r\n\t]+")
   .Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
}

public static class OeNormalizer
{
 public static (string Standard, string Key) Normalize(string value)
 {
  // 先统一全角字符和破折号，再保留展示格式并另生成紧凑搜索键。
  var s=value.Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant().Replace('−','-').Replace('‐','-').Replace('‑','-').Replace('–','-').Replace('—','-');
  s=System.Text.RegularExpressions.Regex.Replace(s,@"\s+","");
  var key=System.Text.RegularExpressions.Regex.Replace(s,@"[\s\-‐‑‒–—_/\\.,]+","");
  return(s,key);
 }
}

public static class PasswordHasher
{
 public static string Hash(string password) { var salt=RandomNumberGenerator.GetBytes(16); var hash=Rfc2898DeriveBytes.Pbkdf2(password,salt,210000,HashAlgorithmName.SHA256,32); return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}"; }
 public static bool Verify(string password,string stored) { try { var p=stored.Split('.'); var salt=Convert.FromBase64String(p[0]); var expected=Convert.FromBase64String(p[1]); var actual=Rfc2898DeriveBytes.Pbkdf2(password,salt,210000,HashAlgorithmName.SHA256,expected.Length); return CryptographicOperations.FixedTimeEquals(actual,expected); } catch { return false; } }
}

public static class DtoMapper
{
 public static ProductDto Product(ProductEntity p)
 {
  string? SystemValue(string key)=>p.FieldValues.FirstOrDefault(x=>x.Field.SystemKey==key)?.Value;
  return new ProductDto(p.Id,SystemValue("sku")??p.Sku,SystemValue("name")??p.Name,SystemValue("brand")??p.Brand?.Name,null,SystemValue("description")??p.Description,p.IsActive,p.Oes.Select(x=>x.OriginalValue).Distinct().ToArray(),p.Images.OrderByDescending(x=>x.IsPrimary).ThenBy(x=>x.SortOrder).Select(x=>new ProductImageDto(x.Id,x.SourceType,x.Location,x.OriginalName,x.IsPrimary,x.SortOrder)).ToArray(),p.FieldValues.ToDictionary(x=>x.Field.Name,x=>x.Value),p.CreatedAtUtc,p.UpdatedAtUtc,p.CreatedByUsername,p.UpdatedByUsername,p.FieldValues.ToDictionary(x=>x.FieldId.ToString(),x=>x.Value),p.CustomerNumbers.Select(x=>x.OriginalValue).Distinct().ToArray());
 }
 public static BatchTaskDto Task(BatchTaskEntity t)=>new(t.Id,t.FileName,t.CreatedAtUtc,t.TotalRows,t.UniqueMatches,t.MultipleMatches,t.Unmatched,t.Errors);
}

public static class DatabaseInitializer
{
 public static async Task ResetAdminPasswordAsync(ServerConfig config,string newPassword)
 {
  if(newPassword.Length<10)throw new InvalidOperationException("新密码至少需要 10 位");
  await using var db=DatabaseFactory.Create(config);
  var admin=await db.Users.FirstOrDefaultAsync(x=>x.Username=="admin");
  if(admin is null)throw new InvalidOperationException("尚无 admin 账号，请先初始化数据库");
  admin.PasswordHash=PasswordHasher.Hash(newPassword);
  admin.Role="管理员";
  admin.IsAdministrator=true;
  db.OperationLogs.Add(new OperationLogEntity{OccurredAtUtc=DateTime.UtcNow,UserId=admin.Id,Username="admin",DisplayName=admin.DisplayName,Module="用户管理",ActionType="密码重置",ObjectType="UserEntity",ObjectId=admin.Id.ToString(),ObjectName="admin",Summary="服务端管理员重置了 admin 密码"});
  await db.SaveChangesAsync();
 }

 public static async Task InitializeAsync(ServerConfig c)
 {
  var builder=new DbContextOptionsBuilder<ResourceDb>().UseSqlServer(DatabaseFactory.ConnectionString(c)); await using var db=new ResourceDb(builder.Options);
  await db.Database.EnsureCreatedAsync();
  // 对于已有但不完整的数据库，只补建缺少的表和索引，不改写或删除业务数据。
  await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.Brands',N'U') IS NULL CREATE TABLE dbo.Brands(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(200) NOT NULL,IsActive BIT NOT NULL DEFAULT 1);
IF OBJECT_ID(N'dbo.Categories',N'U') IS NULL CREATE TABLE dbo.Categories(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(200) NOT NULL,IsActive BIT NOT NULL DEFAULT 1);
IF OBJECT_ID(N'dbo.Products',N'U') IS NULL CREATE TABLE dbo.Products(Id BIGINT IDENTITY PRIMARY KEY,Sku NVARCHAR(64) NOT NULL,Name NVARCHAR(200) NOT NULL,BrandId BIGINT NULL,CategoryId BIGINT NULL,Description NVARCHAR(MAX) NULL,IsActive BIT NOT NULL DEFAULT 1,CreatedAtUtc DATETIME2 NOT NULL,UpdatedAtUtc DATETIME2 NOT NULL,CONSTRAINT FK_Products_Brands FOREIGN KEY(BrandId) REFERENCES dbo.Brands(Id),CONSTRAINT FK_Products_Categories FOREIGN KEY(CategoryId) REFERENCES dbo.Categories(Id));
IF OBJECT_ID(N'dbo.OECodes',N'U') IS NULL CREATE TABLE dbo.OECodes(Id BIGINT IDENTITY PRIMARY KEY,StandardValue NVARCHAR(100) NOT NULL,MatchKey NVARCHAR(100) NOT NULL);
IF OBJECT_ID(N'dbo.ProductOECodes',N'U') IS NULL CREATE TABLE dbo.ProductOECodes(ProductId BIGINT NOT NULL,OeId BIGINT NOT NULL,OriginalValue NVARCHAR(100) NOT NULL,CONSTRAINT PK_ProductOECodes PRIMARY KEY(ProductId,OeId),CONSTRAINT FK_ProductOECodes_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id),CONSTRAINT FK_ProductOECodes_OECodes FOREIGN KEY(OeId) REFERENCES dbo.OECodes(Id));
IF OBJECT_ID(N'dbo.ProductImages',N'U') IS NULL CREATE TABLE dbo.ProductImages(Id BIGINT IDENTITY PRIMARY KEY,ProductId BIGINT NOT NULL,SourceType NVARCHAR(20) NOT NULL,Location NVARCHAR(1000) NOT NULL,OriginalName NVARCHAR(255) NULL,ContentType NVARCHAR(100) NULL,FileSize BIGINT NULL,IsPrimary BIT NOT NULL,SortOrder INT NOT NULL,CreatedAtUtc DATETIME2 NOT NULL,CONSTRAINT FK_ProductImages_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id));
IF OBJECT_ID(N'dbo.Users',N'U') IS NULL CREATE TABLE dbo.Users(Id BIGINT IDENTITY PRIMARY KEY,Username NVARCHAR(100) NOT NULL,PasswordHash NVARCHAR(500) NOT NULL,Role NVARCHAR(20) NOT NULL,IsActive BIT NOT NULL,CreatedAtUtc DATETIME2 NOT NULL);
IF OBJECT_ID(N'dbo.BatchQueryTasks',N'U') IS NULL CREATE TABLE dbo.BatchQueryTasks(Id BIGINT IDENTITY PRIMARY KEY,UserId BIGINT NOT NULL,FileName NVARCHAR(255) NOT NULL,TotalRows INT NOT NULL,UniqueMatches INT NOT NULL,MultipleMatches INT NOT NULL,Unmatched INT NOT NULL,Errors INT NOT NULL,CreatedAtUtc DATETIME2 NOT NULL,CONSTRAINT FK_BatchQueryTasks_Users FOREIGN KEY(UserId) REFERENCES dbo.Users(Id));
IF OBJECT_ID(N'dbo.BatchQueryResults',N'U') IS NULL CREATE TABLE dbo.BatchQueryResults(Id BIGINT IDENTITY PRIMARY KEY,TaskId BIGINT NOT NULL,RowNumber INT NOT NULL,OriginalOe NVARCHAR(500) NOT NULL,StandardizedOe NVARCHAR(100) NULL,Status NVARCHAR(20) NOT NULL,MatchCount INT NOT NULL,CandidatesJson NVARCHAR(MAX) NOT NULL,Error NVARCHAR(1000) NULL,CONSTRAINT FK_BatchQueryResults_Tasks FOREIGN KEY(TaskId) REFERENCES dbo.BatchQueryTasks(Id));
IF EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Products_Sku' AND object_id=OBJECT_ID(N'dbo.Products') AND filter_definition IS NULL) DROP INDEX IX_Products_Sku ON dbo.Products;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Products_Sku' AND object_id=OBJECT_ID(N'dbo.Products')) CREATE UNIQUE INDEX IX_Products_Sku ON dbo.Products(Sku) WHERE Sku<>N'';
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_OECodes_MatchKey' AND object_id=OBJECT_ID(N'dbo.OECodes')) CREATE UNIQUE INDEX IX_OECodes_MatchKey ON dbo.OECodes(MatchKey);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Brands_Name' AND object_id=OBJECT_ID(N'dbo.Brands')) CREATE UNIQUE INDEX IX_Brands_Name ON dbo.Brands(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Categories_Name' AND object_id=OBJECT_ID(N'dbo.Categories')) CREATE UNIQUE INDEX IX_Categories_Name ON dbo.Categories(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Users_Username' AND object_id=OBJECT_ID(N'dbo.Users')) CREATE UNIQUE INDEX IX_Users_Username ON dbo.Users(Username);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_BatchQueryResults_TaskId_RowNumber' AND object_id=OBJECT_ID(N'dbo.BatchQueryResults')) CREATE UNIQUE INDEX IX_BatchQueryResults_TaskId_RowNumber ON dbo.BatchQueryResults(TaskId,RowNumber);");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryTasks',N'SourceWorkbook') IS NULL ALTER TABLE dbo.BatchQueryTasks ADD SourceWorkbook VARBINARY(MAX) NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryResults',N'SourceSheetName') IS NULL ALTER TABLE dbo.BatchQueryResults ADD SourceSheetName NVARCHAR(128) NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryResults',N'SourceRowNumber') IS NULL ALTER TABLE dbo.BatchQueryResults ADD SourceRowNumber INT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryResults',N'SourceColumnNumber') IS NULL ALTER TABLE dbo.BatchQueryResults ADD SourceColumnNumber INT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryResults',N'OriginalOe') IS NOT NULL AND EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.BatchQueryResults') AND name=N'OriginalOe' AND max_length<>-1) ALTER TABLE dbo.BatchQueryResults ALTER COLUMN OriginalOe NVARCHAR(MAX) NOT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.BatchQueryResults',N'StandardizedOe') IS NOT NULL AND EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.BatchQueryResults') AND name=N'StandardizedOe' AND max_length<>-1) ALTER TABLE dbo.BatchQueryResults ALTER COLUMN StandardizedOe NVARCHAR(MAX) NULL;");
  // 全局导出字段配置保存在数据库，所有客户端读取同一份设置。
  await db.Database.ExecuteSqlRawAsync("IF OBJECT_ID(N'dbo.ApplicationSettings',N'U') IS NULL CREATE TABLE dbo.ApplicationSettings([Key] NVARCHAR(100) NOT NULL CONSTRAINT PK_ApplicationSettings PRIMARY KEY,[Value] NVARCHAR(MAX) NOT NULL);");
  await db.Database.ExecuteSqlRawAsync(@"IF OBJECT_ID(N'dbo.OperationLogs',N'U') IS NULL CREATE TABLE dbo.OperationLogs(Id BIGINT IDENTITY PRIMARY KEY,OccurredAtUtc DATETIME2 NOT NULL,UserId BIGINT NULL,Username NVARCHAR(100) NOT NULL,DisplayName NVARCHAR(200) NOT NULL,IpAddress NVARCHAR(64) NULL,Module NVARCHAR(100) NOT NULL,ActionType NVARCHAR(50) NOT NULL,ObjectType NVARCHAR(100) NOT NULL,ObjectId NVARCHAR(200) NULL,ObjectName NVARCHAR(500) NULL,Summary NVARCHAR(1000) NOT NULL,BeforeJson NVARCHAR(MAX) NULL,AfterJson NVARCHAR(MAX) NULL);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_OperationLogs_OccurredAtUtc' AND object_id=OBJECT_ID(N'dbo.OperationLogs')) CREATE INDEX IX_OperationLogs_OccurredAtUtc ON dbo.OperationLogs(OccurredAtUtc DESC);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_OperationLogs_Module_ActionType_OccurredAtUtc' AND object_id=OBJECT_ID(N'dbo.OperationLogs')) CREATE INDEX IX_OperationLogs_Module_ActionType_OccurredAtUtc ON dbo.OperationLogs(Module,ActionType,OccurredAtUtc DESC);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_OperationLogs_Username_OccurredAtUtc' AND object_id=OBJECT_ID(N'dbo.OperationLogs')) CREATE INDEX IX_OperationLogs_Username_OccurredAtUtc ON dbo.OperationLogs(Username,OccurredAtUtc DESC);");
  await db.Database.ExecuteSqlRawAsync("IF NOT EXISTS(SELECT 1 FROM dbo.ApplicationSettings WHERE [Key]=N'BatchQueryExportFields') INSERT dbo.ApplicationSettings([Key],[Value]) VALUES(N'BatchQueryExportFields',N'[\"sku\",\"image\"]');");
  // 每个补列语句单独执行，SQL Server 随后编译的语句即可识别新列。
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'PermissionsJson') IS NULL ALTER TABLE dbo.Users ADD PermissionsJson NVARCHAR(500) NOT NULL CONSTRAINT DF_Users_PermissionsJson DEFAULT N'[]';");
  // 幂等补列，升级旧库不重建、不清除已有用户配置。
  // ExecuteSqlRaw 使用格式字符串，SQL 中的 JSON 花括号必须双写以保留字面量。
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'ProductListWidthsJson') IS NULL ALTER TABLE dbo.Users ADD ProductListWidthsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Users_ProductListWidthsJson DEFAULT N'{{}}';");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'ProductListColumnsJson') IS NULL ALTER TABLE dbo.Users ADD ProductListColumnsJson NVARCHAR(4000) NOT NULL CONSTRAINT DF_Users_ProductListColumnsJson DEFAULT N'[]';");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'SearchFieldsJson') IS NULL ALTER TABLE dbo.Users ADD SearchFieldsJson NVARCHAR(4000) NOT NULL CONSTRAINT DF_Users_SearchFieldsJson DEFAULT N'null';");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'SearchPageSize') IS NULL ALTER TABLE dbo.Users ADD SearchPageSize INT NOT NULL CONSTRAINT DF_Users_SearchPageSize DEFAULT 20;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'ArchivePageSize') IS NULL ALTER TABLE dbo.Users ADD ArchivePageSize INT NOT NULL CONSTRAINT DF_Users_ArchivePageSize DEFAULT 20;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'BatchFuzzyMatchEnabled') IS NULL ALTER TABLE dbo.Users ADD BatchFuzzyMatchEnabled BIT NOT NULL CONSTRAINT DF_Users_BatchFuzzyMatchEnabled DEFAULT 0;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'BatchFuzzyMatchThreshold') IS NULL ALTER TABLE dbo.Users ADD BatchFuzzyMatchThreshold INT NOT NULL CONSTRAINT DF_Users_BatchFuzzyMatchThreshold DEFAULT 95;");
  await db.Database.ExecuteSqlRawAsync("""DECLARE @defaultName sysname; DECLARE @defaultValue nvarchar(4000); DECLARE @dropSql nvarchar(4000); SELECT @defaultName=dc.name,@defaultValue=dc.definition FROM sys.default_constraints dc JOIN sys.columns c ON c.default_object_id=dc.object_id WHERE c.object_id=OBJECT_ID(N'dbo.Users') AND c.name=N'BatchFuzzyMatchThreshold'; IF @defaultName IS NULL OR TRY_CONVERT(int,REPLACE(REPLACE(@defaultValue,N'(',N''),N')',N''))<>95 BEGIN IF @defaultName IS NOT NULL BEGIN SET @dropSql=N'ALTER TABLE dbo.Users DROP CONSTRAINT '+QUOTENAME(@defaultName); EXEC(@dropSql); END; ALTER TABLE dbo.Users ADD CONSTRAINT DF_Users_BatchFuzzyMatchThreshold DEFAULT 95 FOR BatchFuzzyMatchThreshold; END;""");
   await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'DevelopmentListWidthsJson') IS NULL ALTER TABLE dbo.Users ADD DevelopmentListWidthsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Users_DevelopmentListWidthsJson DEFAULT N'{{}}';");
   await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'DevelopmentListColumnsJson') IS NULL ALTER TABLE dbo.Users ADD DevelopmentListColumnsJson NVARCHAR(4000) NOT NULL CONSTRAINT DF_Users_DevelopmentListColumnsJson DEFAULT N'[]';");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'DisplayName') IS NULL ALTER TABLE dbo.Users ADD DisplayName NVARCHAR(200) NOT NULL CONSTRAINT DF_Users_DisplayName DEFAULT N'';");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'RoleId') IS NULL ALTER TABLE dbo.Users ADD RoleId BIGINT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'IsAdministrator') IS NULL ALTER TABLE dbo.Users ADD IsAdministrator BIT NOT NULL CONSTRAINT DF_Users_IsAdministrator DEFAULT 0;");
  await db.Database.ExecuteSqlRawAsync("IF EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Users') AND name=N'Role' AND max_length<200) ALTER TABLE dbo.Users ALTER COLUMN Role NVARCHAR(100) NOT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Users',N'PermissionsJson') IS NOT NULL AND EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Users') AND name=N'PermissionsJson' AND max_length<>-1 AND max_length<4000) ALTER TABLE dbo.Users ALTER COLUMN PermissionsJson NVARCHAR(2000) NOT NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Products',N'CreatedByUsername') IS NULL ALTER TABLE dbo.Products ADD CreatedByUsername NVARCHAR(100) NULL;");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.Products',N'UpdatedByUsername') IS NULL ALTER TABLE dbo.Products ADD UpdatedByUsername NVARCHAR(100) NULL;");
  // 旧库可能尚无动态字段和客户号表，先按当前结构幂等补齐，再运行字段迁移。
  await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.ProductFields',N'U') IS NULL CREATE TABLE dbo.ProductFields(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(100) NOT NULL,Type NVARCHAR(20) NOT NULL,IsActive BIT NOT NULL DEFAULT 1,SystemKey NVARCHAR(50) NULL);
IF COL_LENGTH(N'dbo.ProductFields',N'SystemKey') IS NULL ALTER TABLE dbo.ProductFields ADD SystemKey NVARCHAR(50) NULL;
IF OBJECT_ID(N'dbo.ProductFieldOptions',N'U') IS NULL CREATE TABLE dbo.ProductFieldOptions(Id BIGINT IDENTITY PRIMARY KEY,FieldId BIGINT NOT NULL,Name NVARCHAR(200) NOT NULL,IsActive BIT NOT NULL DEFAULT 1,CONSTRAINT FK_ProductFieldOptions_Fields FOREIGN KEY(FieldId) REFERENCES dbo.ProductFields(Id));
IF OBJECT_ID(N'dbo.ProductFieldValues',N'U') IS NULL CREATE TABLE dbo.ProductFieldValues(Id BIGINT IDENTITY PRIMARY KEY,ProductId BIGINT NOT NULL,FieldId BIGINT NOT NULL,Value NVARCHAR(2000) NOT NULL,CONSTRAINT FK_ProductFieldValues_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id),CONSTRAINT FK_ProductFieldValues_Fields FOREIGN KEY(FieldId) REFERENCES dbo.ProductFields(Id));
IF OBJECT_ID(N'dbo.CustomerNumbers',N'U') IS NULL CREATE TABLE dbo.CustomerNumbers(Id BIGINT IDENTITY PRIMARY KEY,StandardValue NVARCHAR(100) NOT NULL,MatchKey NVARCHAR(100) NOT NULL);
IF OBJECT_ID(N'dbo.ProductCustomerNumbers',N'U') IS NULL CREATE TABLE dbo.ProductCustomerNumbers(ProductId BIGINT NOT NULL,CustomerNumberId BIGINT NOT NULL,OriginalValue NVARCHAR(100) NOT NULL,CONSTRAINT PK_ProductCustomerNumbers PRIMARY KEY(ProductId,CustomerNumberId),CONSTRAINT FK_ProductCustomerNumbers_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id),CONSTRAINT FK_ProductCustomerNumbers_CustomerNumbers FOREIGN KEY(CustomerNumberId) REFERENCES dbo.CustomerNumbers(Id));
IF OBJECT_ID(N'dbo.NumberRecords',N'U') IS NULL CREATE TABLE dbo.NumberRecords(Id BIGINT IDENTITY PRIMARY KEY,Number NVARCHAR(20) NOT NULL,DateKey NCHAR(6) NOT NULL,Sequence INT NOT NULL,UserId BIGINT NOT NULL,UserDisplayName NVARCHAR(200) NOT NULL,Remark NVARCHAR(1000) NOT NULL,CreatedAtUtc DATETIME2 NOT NULL,IsSaved BIT NOT NULL,CONSTRAINT FK_NumberRecords_Users FOREIGN KEY(UserId) REFERENCES dbo.Users(Id));");
  await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.DevelopmentRecords',N'U') IS NULL CREATE TABLE dbo.DevelopmentRecords(Id BIGINT IDENTITY PRIMARY KEY,Sku NVARCHAR(64) NOT NULL CONSTRAINT DF_DevelopmentRecords_Sku DEFAULT N'',IsActive BIT NOT NULL CONSTRAINT DF_DevelopmentRecords_IsActive DEFAULT 1,CreatedAtUtc DATETIME2 NOT NULL,UpdatedAtUtc DATETIME2 NOT NULL,CreatedByUsername NVARCHAR(100) NULL,UpdatedByUsername NVARCHAR(100) NULL);
IF OBJECT_ID(N'dbo.DevelopmentFields',N'U') IS NULL CREATE TABLE dbo.DevelopmentFields(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(100) NOT NULL,Type NVARCHAR(20) NOT NULL,GroupName NVARCHAR(100) NOT NULL CONSTRAINT DF_DevelopmentFields_GroupName DEFAULT N'',IsActive BIT NOT NULL CONSTRAINT DF_DevelopmentFields_IsActive DEFAULT 1);
IF COL_LENGTH(N'dbo.DevelopmentFields',N'GroupName') IS NULL ALTER TABLE dbo.DevelopmentFields ADD GroupName NVARCHAR(100) NOT NULL CONSTRAINT DF_DevelopmentFields_GroupName DEFAULT N'';
IF OBJECT_ID(N'dbo.DevelopmentFieldOptions',N'U') IS NULL CREATE TABLE dbo.DevelopmentFieldOptions(Id BIGINT IDENTITY PRIMARY KEY,FieldId BIGINT NOT NULL,Name NVARCHAR(200) NOT NULL,IsActive BIT NOT NULL CONSTRAINT DF_DevelopmentFieldOptions_IsActive DEFAULT 1,CONSTRAINT FK_DevelopmentFieldOptions_Fields FOREIGN KEY(FieldId) REFERENCES dbo.DevelopmentFields(Id));
IF OBJECT_ID(N'dbo.DevelopmentFieldValues',N'U') IS NULL CREATE TABLE dbo.DevelopmentFieldValues(Id BIGINT IDENTITY PRIMARY KEY,RecordId BIGINT NOT NULL,FieldId BIGINT NOT NULL,Value NVARCHAR(2000) NOT NULL,CONSTRAINT FK_DevelopmentFieldValues_Records FOREIGN KEY(RecordId) REFERENCES dbo.DevelopmentRecords(Id),CONSTRAINT FK_DevelopmentFieldValues_Fields FOREIGN KEY(FieldId) REFERENCES dbo.DevelopmentFields(Id));
IF OBJECT_ID(N'dbo.DevelopmentRecordMilestoneBindings',N'U') IS NULL CREATE TABLE dbo.DevelopmentRecordMilestoneBindings(Id BIGINT IDENTITY PRIMARY KEY,RecordId BIGINT NOT NULL,FieldId BIGINT NOT NULL,IsHidden BIT NOT NULL CONSTRAINT DF_DevelopmentRecordMilestoneBindings_IsHidden DEFAULT 0,CONSTRAINT FK_DevelopmentRecordMilestoneBindings_Records FOREIGN KEY(RecordId) REFERENCES dbo.DevelopmentRecords(Id),CONSTRAINT FK_DevelopmentRecordMilestoneBindings_Fields FOREIGN KEY(FieldId) REFERENCES dbo.DevelopmentFields(Id));
IF OBJECT_ID(N'dbo.DevelopmentImages',N'U') IS NULL CREATE TABLE dbo.DevelopmentImages(Id BIGINT IDENTITY PRIMARY KEY,RecordId BIGINT NOT NULL,SourceType NVARCHAR(20) NOT NULL,Location NVARCHAR(1000) NOT NULL,OriginalName NVARCHAR(255) NULL,ContentType NVARCHAR(100) NULL,FileSize BIGINT NULL,IsPrimary BIT NOT NULL,SortOrder INT NOT NULL,CreatedAtUtc DATETIME2 NOT NULL,CONSTRAINT FK_DevelopmentImages_Records FOREIGN KEY(RecordId) REFERENCES dbo.DevelopmentRecords(Id));
IF OBJECT_ID(N'dbo.DevelopmentMilestoneStages',N'U') IS NULL CREATE TABLE dbo.DevelopmentMilestoneStages(Id BIGINT IDENTITY PRIMARY KEY,FieldId BIGINT NOT NULL,Name NVARCHAR(200) NOT NULL,SortOrder INT NOT NULL,IsActive BIT NOT NULL CONSTRAINT DF_DevelopmentMilestoneStages_IsActive DEFAULT 1,CONSTRAINT FK_DevelopmentMilestoneStages_Fields FOREIGN KEY(FieldId) REFERENCES dbo.DevelopmentFields(Id));
IF OBJECT_ID(N'dbo.DevelopmentMilestoneProgress',N'U') IS NULL CREATE TABLE dbo.DevelopmentMilestoneProgress(Id BIGINT IDENTITY PRIMARY KEY,RecordId BIGINT NOT NULL,StageTemplateId BIGINT NOT NULL,StageName NVARCHAR(200) NOT NULL,SortOrder INT NOT NULL,Owner NVARCHAR(200) NULL,StartDate DATE NULL,DueDate DATE NULL,CompletedDate DATE NULL,IsCompleted BIT NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_IsCompleted DEFAULT 0,IsBlocked BIT NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_IsBlocked DEFAULT 0,IsHidden BIT NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_IsHidden DEFAULT 0,CONSTRAINT FK_DevelopmentMilestoneProgress_Records FOREIGN KEY(RecordId) REFERENCES dbo.DevelopmentRecords(Id),CONSTRAINT FK_DevelopmentMilestoneProgress_Stages FOREIGN KEY(StageTemplateId) REFERENCES dbo.DevelopmentMilestoneStages(Id));
IF COL_LENGTH(N'dbo.DevelopmentMilestoneProgress',N'StageName') IS NULL ALTER TABLE dbo.DevelopmentMilestoneProgress ADD StageName NVARCHAR(200) NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_StageName DEFAULT N'';
IF COL_LENGTH(N'dbo.DevelopmentMilestoneProgress',N'SortOrder') IS NULL ALTER TABLE dbo.DevelopmentMilestoneProgress ADD SortOrder INT NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_SortOrder DEFAULT 0;
IF COL_LENGTH(N'dbo.DevelopmentMilestoneProgress',N'IsHidden') IS NULL ALTER TABLE dbo.DevelopmentMilestoneProgress ADD IsHidden BIT NOT NULL CONSTRAINT DF_DevelopmentMilestoneProgress_IsHidden DEFAULT 0;
IF COL_LENGTH(N'dbo.DevelopmentMilestoneProgress',N'Remark') IS NULL ALTER TABLE dbo.DevelopmentMilestoneProgress ADD Remark NVARCHAR(2000) NULL;
UPDATE progress SET StageName=stage.Name,SortOrder=stage.SortOrder FROM dbo.DevelopmentMilestoneProgress progress JOIN dbo.DevelopmentMilestoneStages stage ON stage.Id=progress.StageTemplateId WHERE progress.StageName=N'';
INSERT INTO dbo.DevelopmentRecordMilestoneBindings(RecordId,FieldId,IsHidden) SELECT progress.RecordId,stage.FieldId,CONVERT(bit,CASE WHEN SUM(CASE WHEN progress.IsHidden=0 THEN 1 ELSE 0 END)>0 THEN 0 ELSE 1 END) FROM dbo.DevelopmentMilestoneProgress progress JOIN dbo.DevelopmentMilestoneStages stage ON stage.Id=progress.StageTemplateId WHERE NOT EXISTS(SELECT 1 FROM dbo.DevelopmentRecordMilestoneBindings binding WHERE binding.RecordId=progress.RecordId AND binding.FieldId=stage.FieldId) GROUP BY progress.RecordId,stage.FieldId;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentRecords_Sku' AND object_id=OBJECT_ID(N'dbo.DevelopmentRecords')) CREATE UNIQUE INDEX IX_DevelopmentRecords_Sku ON dbo.DevelopmentRecords(Sku) WHERE Sku<>N'';
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentRecords_IsActive' AND object_id=OBJECT_ID(N'dbo.DevelopmentRecords')) CREATE INDEX IX_DevelopmentRecords_IsActive ON dbo.DevelopmentRecords(IsActive);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentFields_Name' AND object_id=OBJECT_ID(N'dbo.DevelopmentFields')) CREATE UNIQUE INDEX IX_DevelopmentFields_Name ON dbo.DevelopmentFields(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentFieldOptions_FieldId_Name' AND object_id=OBJECT_ID(N'dbo.DevelopmentFieldOptions')) CREATE UNIQUE INDEX IX_DevelopmentFieldOptions_FieldId_Name ON dbo.DevelopmentFieldOptions(FieldId,Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentFieldValues_RecordId_FieldId' AND object_id=OBJECT_ID(N'dbo.DevelopmentFieldValues')) CREATE UNIQUE INDEX IX_DevelopmentFieldValues_RecordId_FieldId ON dbo.DevelopmentFieldValues(RecordId,FieldId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentRecordMilestoneBindings_RecordId_FieldId' AND object_id=OBJECT_ID(N'dbo.DevelopmentRecordMilestoneBindings')) CREATE UNIQUE INDEX IX_DevelopmentRecordMilestoneBindings_RecordId_FieldId ON dbo.DevelopmentRecordMilestoneBindings(RecordId,FieldId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentImages_RecordId' AND object_id=OBJECT_ID(N'dbo.DevelopmentImages')) CREATE INDEX IX_DevelopmentImages_RecordId ON dbo.DevelopmentImages(RecordId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentMilestoneStages_FieldId_Name' AND object_id=OBJECT_ID(N'dbo.DevelopmentMilestoneStages')) CREATE UNIQUE INDEX IX_DevelopmentMilestoneStages_FieldId_Name ON dbo.DevelopmentMilestoneStages(FieldId,Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentMilestoneStages_FieldId_SortOrder' AND object_id=OBJECT_ID(N'dbo.DevelopmentMilestoneStages')) CREATE INDEX IX_DevelopmentMilestoneStages_FieldId_SortOrder ON dbo.DevelopmentMilestoneStages(FieldId,SortOrder);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_DevelopmentMilestoneProgress_RecordId_StageTemplateId' AND object_id=OBJECT_ID(N'dbo.DevelopmentMilestoneProgress')) CREATE UNIQUE INDEX IX_DevelopmentMilestoneProgress_RecordId_StageTemplateId ON dbo.DevelopmentMilestoneProgress(RecordId,StageTemplateId);");
  await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH(N'dbo.ProductFields',N'SystemKey') IS NULL ALTER TABLE dbo.ProductFields ADD SystemKey NVARCHAR(50) NULL;");
  await db.Database.ExecuteSqlRawAsync("IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_ProductFields_SystemKey' AND object_id=OBJECT_ID(N'dbo.ProductFields')) CREATE UNIQUE INDEX IX_ProductFields_SystemKey ON dbo.ProductFields(SystemKey) WHERE SystemKey IS NOT NULL;");
  // 固定产品列迁移为稳定 ID 字段，旧列暂作兼容镜像。
  await db.Database.ExecuteSqlRawAsync(@"
DECLARE @SeedDefaultProductFields BIT=CASE WHEN NOT EXISTS(SELECT 1 FROM dbo.ProductFields) THEN 1 ELSE 0 END;
 IF NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'sku') AND EXISTS(SELECT 1 FROM dbo.ProductFields WHERE Name=N'SKU' AND SystemKey IS NULL) UPDATE TOP(1) dbo.ProductFields SET SystemKey=N'sku',Type=N'Text' WHERE Name=N'SKU' AND SystemKey IS NULL;
 IF NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'sku') INSERT dbo.ProductFields(Name,Type,SystemKey,IsActive) VALUES(N'SKU',N'Text',N'sku',1);
 DELETE FROM dbo.ProductFieldValues WHERE FieldId IN (SELECT Id FROM dbo.ProductFields WHERE SystemKey=N'name' OR Name=N'产品名称');
 DELETE FROM dbo.ProductFieldOptions WHERE FieldId IN (SELECT Id FROM dbo.ProductFields WHERE SystemKey=N'name' OR Name=N'产品名称');
 DELETE FROM dbo.ProductFields WHERE SystemKey=N'name' OR Name=N'产品名称';
IF NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'brand') AND EXISTS(SELECT 1 FROM dbo.ProductFields WHERE Type=N'Brand' AND SystemKey IS NULL) UPDATE dbo.ProductFields SET SystemKey=N'brand',Type=N'Select' WHERE Id=(SELECT TOP(1) Id FROM dbo.ProductFields WHERE Type=N'Brand' AND SystemKey IS NULL ORDER BY Id);
 IF NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'brand') AND EXISTS(SELECT 1 FROM dbo.ProductFields WHERE Name=N'品牌' AND SystemKey IS NULL) UPDATE TOP(1) dbo.ProductFields SET SystemKey=N'brand',Type=N'Select' WHERE Name=N'品牌' AND SystemKey IS NULL;
 IF @SeedDefaultProductFields=1 AND NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'brand') INSERT dbo.ProductFields(Name,Type,SystemKey,IsActive) VALUES(N'品牌',N'Select',N'brand',1);
 IF NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'description') AND EXISTS(SELECT 1 FROM dbo.ProductFields WHERE Name=N'产品描述' AND SystemKey IS NULL) UPDATE TOP(1) dbo.ProductFields SET SystemKey=N'description',Type=N'Text' WHERE Name=N'产品描述' AND SystemKey IS NULL;
 IF @SeedDefaultProductFields=1 AND NOT EXISTS(SELECT 1 FROM dbo.ProductFields WHERE SystemKey=N'description') INSERT dbo.ProductFields(Name,Type,SystemKey,IsActive) VALUES(N'产品描述',N'Text',N'description',1);
IF NOT EXISTS(SELECT 1 FROM dbo.ProductFieldOptions o JOIN dbo.ProductFields f ON f.Id=o.FieldId WHERE f.SystemKey=N'brand')
 INSERT dbo.ProductFieldOptions(FieldId,Name,IsActive) SELECT f.Id,b.Name,b.IsActive FROM dbo.ProductFields f CROSS JOIN dbo.Brands b WHERE f.SystemKey=N'brand' AND NOT EXISTS(SELECT 1 FROM dbo.ProductFieldOptions o WHERE o.FieldId=f.Id AND o.Name=b.Name);
IF OBJECT_ID(N'dbo.ProductFieldValues',N'U') IS NOT NULL
BEGIN
 INSERT dbo.ProductFieldValues(ProductId,FieldId,Value) SELECT p.Id,f.Id,p.Sku FROM dbo.Products p CROSS JOIN dbo.ProductFields f WHERE f.SystemKey=N'sku' AND NOT EXISTS(SELECT 1 FROM dbo.ProductFieldValues v WHERE v.ProductId=p.Id AND v.FieldId=f.Id);
 INSERT dbo.ProductFieldValues(ProductId,FieldId,Value) SELECT p.Id,f.Id,b.Name FROM dbo.Products p JOIN dbo.Brands b ON b.Id=p.BrandId CROSS JOIN dbo.ProductFields f WHERE f.SystemKey=N'brand' AND NOT EXISTS(SELECT 1 FROM dbo.ProductFieldValues v WHERE v.ProductId=p.Id AND v.FieldId=f.Id);
 INSERT dbo.ProductFieldValues(ProductId,FieldId,Value) SELECT p.Id,f.Id,p.Description FROM dbo.Products p CROSS JOIN dbo.ProductFields f WHERE f.SystemKey=N'description' AND p.Description IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.ProductFieldValues v WHERE v.ProductId=p.Id AND v.FieldId=f.Id);
END;");
  await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.Roles',N'U') IS NULL CREATE TABLE dbo.Roles(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(100) NOT NULL,PermissionsJson NVARCHAR(2000) NOT NULL,IsSystemRole BIT NOT NULL DEFAULT 0,CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME());
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Roles_Name' AND object_id=OBJECT_ID(N'dbo.Roles')) CREATE UNIQUE INDEX IX_Roles_Name ON dbo.Roles(Name);
IF OBJECT_ID(N'dbo.ProductFields',N'U') IS NULL CREATE TABLE dbo.ProductFields(Id BIGINT IDENTITY PRIMARY KEY,Name NVARCHAR(100) NOT NULL,Type NVARCHAR(20) NOT NULL,IsActive BIT NOT NULL DEFAULT 1);
IF OBJECT_ID(N'dbo.ProductFieldOptions',N'U') IS NULL CREATE TABLE dbo.ProductFieldOptions(Id BIGINT IDENTITY PRIMARY KEY,FieldId BIGINT NOT NULL,Name NVARCHAR(200) NOT NULL,IsActive BIT NOT NULL DEFAULT 1,CONSTRAINT FK_ProductFieldOptions_Fields FOREIGN KEY(FieldId) REFERENCES dbo.ProductFields(Id));
IF OBJECT_ID(N'dbo.ProductFieldValues',N'U') IS NULL CREATE TABLE dbo.ProductFieldValues(Id BIGINT IDENTITY PRIMARY KEY,ProductId BIGINT NOT NULL,FieldId BIGINT NOT NULL,Value NVARCHAR(2000) NOT NULL,CONSTRAINT FK_ProductFieldValues_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id),CONSTRAINT FK_ProductFieldValues_Fields FOREIGN KEY(FieldId) REFERENCES dbo.ProductFields(Id));
IF OBJECT_ID(N'dbo.CustomerNumbers',N'U') IS NULL CREATE TABLE dbo.CustomerNumbers(Id BIGINT IDENTITY PRIMARY KEY,StandardValue NVARCHAR(100) NOT NULL,MatchKey NVARCHAR(100) NOT NULL);
IF OBJECT_ID(N'dbo.ProductCustomerNumbers',N'U') IS NULL CREATE TABLE dbo.ProductCustomerNumbers(ProductId BIGINT NOT NULL,CustomerNumberId BIGINT NOT NULL,OriginalValue NVARCHAR(100) NOT NULL,CONSTRAINT PK_ProductCustomerNumbers PRIMARY KEY(ProductId,CustomerNumberId),CONSTRAINT FK_ProductCustomerNumbers_Products FOREIGN KEY(ProductId) REFERENCES dbo.Products(Id),CONSTRAINT FK_ProductCustomerNumbers_CustomerNumbers FOREIGN KEY(CustomerNumberId) REFERENCES dbo.CustomerNumbers(Id));
IF OBJECT_ID(N'dbo.NumberRecords',N'U') IS NULL CREATE TABLE dbo.NumberRecords(Id BIGINT IDENTITY PRIMARY KEY,Number NVARCHAR(20) NOT NULL,DateKey NCHAR(6) NOT NULL,Sequence INT NOT NULL,UserId BIGINT NOT NULL,UserDisplayName NVARCHAR(200) NOT NULL,Remark NVARCHAR(1000) NOT NULL,CreatedAtUtc DATETIME2 NOT NULL,IsSaved BIT NOT NULL,CONSTRAINT FK_NumberRecords_Users FOREIGN KEY(UserId) REFERENCES dbo.Users(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_ProductFields_Name' AND object_id=OBJECT_ID(N'dbo.ProductFields')) CREATE UNIQUE INDEX IX_ProductFields_Name ON dbo.ProductFields(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_ProductFieldOptions_FieldId_Name' AND object_id=OBJECT_ID(N'dbo.ProductFieldOptions')) CREATE UNIQUE INDEX IX_ProductFieldOptions_FieldId_Name ON dbo.ProductFieldOptions(FieldId,Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_ProductFieldValues_ProductId_FieldId' AND object_id=OBJECT_ID(N'dbo.ProductFieldValues')) CREATE UNIQUE INDEX IX_ProductFieldValues_ProductId_FieldId ON dbo.ProductFieldValues(ProductId,FieldId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_CustomerNumbers_MatchKey' AND object_id=OBJECT_ID(N'dbo.CustomerNumbers')) CREATE UNIQUE INDEX IX_CustomerNumbers_MatchKey ON dbo.CustomerNumbers(MatchKey);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_ProductCustomerNumbers_CustomerNumberId' AND object_id=OBJECT_ID(N'dbo.ProductCustomerNumbers')) CREATE INDEX IX_ProductCustomerNumbers_CustomerNumberId ON dbo.ProductCustomerNumbers(CustomerNumberId);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_NumberRecords_Number' AND object_id=OBJECT_ID(N'dbo.NumberRecords')) CREATE UNIQUE INDEX IX_NumberRecords_Number ON dbo.NumberRecords(Number);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_NumberRecords_DateKey_Sequence' AND object_id=OBJECT_ID(N'dbo.NumberRecords')) CREATE UNIQUE INDEX IX_NumberRecords_DateKey_Sequence ON dbo.NumberRecords(DateKey,Sequence);");
  await db.Database.ExecuteSqlRawAsync("UPDATE dbo.Users SET Role=N'Admin',PermissionsJson=N'[]' WHERE Username=N'admin';");
  // 旧内置角色迁入角色表，原有个人权限保留并在有效权限计算时叠加。
  await db.Database.ExecuteSqlRawAsync(@"
UPDATE dbo.Users SET DisplayName=Username WHERE NULLIF(LTRIM(RTRIM(DisplayName)),N'') IS NULL;
UPDATE p SET CreatedByUsername=u.DisplayName FROM dbo.Products p JOIN dbo.Users u ON p.CreatedByUsername=u.Username;
UPDATE p SET UpdatedByUsername=u.DisplayName FROM dbo.Products p JOIN dbo.Users u ON p.UpdatedByUsername=u.Username;
UPDATE dbo.Users SET IsAdministrator=1 WHERE Role=N'Admin';
-- EnsureCreated 生成的 Roles 表可能没有 SQL 默认时间值，因此初始化角色时显式写入 UTC 时间。
IF NOT EXISTS(SELECT 1 FROM dbo.Roles WHERE Name=N'管理员') INSERT dbo.Roles(Name,PermissionsJson,IsSystemRole,CreatedAtUtc) VALUES(N'管理员',N'[""dashboard.view"",""productSearch.view"",""productArchive.view"",""productArchive.create"",""productArchive.edit"",""productArchive.delete"",""categoryArchive.view"",""categoryArchive.create"",""categoryArchive.edit"",""categoryArchive.delete""]',1,SYSUTCDATETIME());
IF NOT EXISTS(SELECT 1 FROM dbo.Roles WHERE Name=N'普通员工') INSERT dbo.Roles(Name,PermissionsJson,IsSystemRole,CreatedAtUtc) VALUES(N'普通员工',N'[""dashboard.view"",""productSearch.view"",""productArchive.view"",""categoryArchive.view"",""numbering.view"",""numbering.create""]',1,SYSUTCDATETIME());
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'batchQuery.view') FROM dbo.Roles r WHERE r.Name=N'管理员' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'batchQuery.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'batchQuery.export') FROM dbo.Roles r WHERE r.Name=N'管理员' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'batchQuery.export');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'batchQuery.configureExport') FROM dbo.Roles r WHERE r.Name=N'管理员' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'batchQuery.configureExport');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'operationLogs.view') FROM dbo.Roles r WHERE r.Name=N'管理员' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'operationLogs.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'productSearch.view') FROM dbo.Roles r WHERE r.Name=N'普通员工' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'productSearch.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'productArchive.view') FROM dbo.Roles r WHERE r.Name=N'普通员工' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'productArchive.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'categoryArchive.view') FROM dbo.Roles r WHERE r.Name=N'普通员工' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'categoryArchive.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'numbering.view') FROM dbo.Roles r WHERE r.Name=N'普通员工' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'numbering.view');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'numbering.create') FROM dbo.Roles r WHERE r.Name=N'普通员工' AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'numbering.create');
UPDATE r SET PermissionsJson=JSON_MODIFY(r.PermissionsJson,'append $',N'dashboard.view') FROM dbo.Roles r WHERE r.Name IN (N'管理员',N'普通员工') AND NOT EXISTS(SELECT 1 FROM OPENJSON(r.PermissionsJson) WHERE [value]=N'dashboard.view');
UPDATE u SET RoleId=r.Id FROM dbo.Users u JOIN dbo.Roles r ON r.Name=CASE u.Role WHEN N'Admin' THEN N'管理员' WHEN N'Employee' THEN N'普通员工' ELSE u.Role END WHERE u.RoleId IS NULL;
UPDATE u SET Role=r.Name FROM dbo.Users u JOIN dbo.Roles r ON r.Id=u.RoleId WHERE u.Role<>r.Name;");
  // 清理已确认移除的固定分类数据，保留空表和可空列兼容旧客户端。
  await db.Database.ExecuteSqlRawAsync(@"
IF COL_LENGTH(N'dbo.Products',N'CategoryId') IS NOT NULL UPDATE dbo.Products SET CategoryId=NULL;
IF OBJECT_ID(N'dbo.ProductFields',N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ProductFieldValues',N'U') IS NOT NULL DELETE FROM dbo.ProductFieldValues WHERE FieldId IN (SELECT Id FROM dbo.ProductFields WHERE Name=N'分类' OR Type=N'Category');
IF OBJECT_ID(N'dbo.ProductFields',N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ProductFieldOptions',N'U') IS NOT NULL DELETE FROM dbo.ProductFieldOptions WHERE FieldId IN (SELECT Id FROM dbo.ProductFields WHERE Name=N'分类' OR Type=N'Category');
IF OBJECT_ID(N'dbo.ProductFields',N'U') IS NOT NULL DELETE FROM dbo.ProductFields WHERE Name=N'分类' OR Type=N'Category';
IF OBJECT_ID(N'dbo.Categories',N'U') IS NOT NULL DELETE FROM dbo.Categories;");
  if(!await db.Users.AnyAsync(x=>x.IsActive&&(x.IsAdministrator||x.Username=="admin")))
  {
   db.Users.Add(new UserEntity{Username="admin",DisplayName="管理员",PasswordHash=PasswordHasher.Hash("admin123456"),Role="",IsAdministrator=true,PermissionsJson="[]"}); await db.SaveChangesAsync();
  }
  var rootAdmin=await db.Users.FirstOrDefaultAsync(x=>x.Username=="admin");var adminRole=await db.Roles.FirstOrDefaultAsync(x=>x.Name=="管理员");if(rootAdmin is not null&&adminRole is not null&&rootAdmin.RoleId is null){rootAdmin.RoleId=adminRole.Id;rootAdmin.Role=adminRole.Name;await db.SaveChangesAsync();}
 }
}

public static class DatabaseFactory
{
 public static string ConnectionString(ServerConfig c)
 {
  // SQL Server 主机名可能从中文输入法粘贴全角逗号或数字；连接协议只接受半角端口字符。
  var host=c.SqlServer.Normalize(System.Text.NormalizationForm.FormKC).Trim();
  if(string.IsNullOrWhiteSpace(host)||host.Contains(';')||host.Contains('='))throw new InvalidOperationException("SQL Server 地址无效，请填写主机名、主机名\\实例名或 主机名,1433。");
  var user=c.DbUser.Trim();
  var b=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder
  {
   DataSource=host,
   InitialCatalog=c.Database.Trim(),
   IntegratedSecurity=string.IsNullOrWhiteSpace(user),
   TrustServerCertificate=true,
   Encrypt=false,
   ConnectTimeout=8
  };
  // 集成认证不应同时写入 SQL 用户名和密码，SQL 认证则成对设置凭据。
  if(!string.IsNullOrWhiteSpace(user)){b.UserID=user;b.Password=c.DbPassword;}
  return b.ConnectionString;
 }
 public static ResourceDb Create(ServerConfig c) { var b=new DbContextOptionsBuilder<ResourceDb>().UseSqlServer(ConnectionString(c)); return new ResourceDb(b.Options); }
}
