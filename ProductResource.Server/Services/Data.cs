using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public sealed class ProductEntity { public long Id { get; set; } public string Sku { get; set; } = ""; public string Name { get; set; } = ""; public long? BrandId { get; set; } public BrandEntity? Brand { get; set; } public long? CategoryId { get; set; } public CategoryEntity? Category { get; set; } public string? Description { get; set; } public bool IsActive { get; set; } = true; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow; public List<ProductOeEntity> Oes { get; set; } = []; public List<ProductImageEntity> Images { get; set; } = []; }
public sealed class OeEntity { public long Id { get; set; } public string StandardValue { get; set; } = ""; public string MatchKey { get; set; } = ""; public List<ProductOeEntity> Products { get; set; } = []; }
public sealed class ProductOeEntity { public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public long OeId { get; set; } public OeEntity Oe { get; set; } = null!; public string OriginalValue { get; set; } = ""; }
public sealed class ProductImageEntity { public long Id { get; set; } public long ProductId { get; set; } public ProductEntity Product { get; set; } = null!; public string SourceType { get; set; } = "Nas"; public string Location { get; set; } = ""; public string? OriginalName { get; set; } public string? ContentType { get; set; } public long? FileSize { get; set; } public bool IsPrimary { get; set; } public int SortOrder { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; }
public sealed class BrandEntity { public long Id { get; set; } public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class CategoryEntity { public long Id { get; set; } public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class UserEntity { public long Id { get; set; } public string Username { get; set; } = ""; public string PasswordHash { get; set; } = ""; public string Role { get; set; } = "Employee"; public bool IsActive { get; set; } = true; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; }
public sealed class BatchTaskEntity { public long Id { get; set; } public long UserId { get; set; } public UserEntity User { get; set; } = null!; public string FileName { get; set; } = ""; public int TotalRows { get; set; } public int UniqueMatches { get; set; } public int MultipleMatches { get; set; } public int Unmatched { get; set; } public int Errors { get; set; } public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public List<BatchResultEntity> Results { get; set; } = []; }
public sealed class BatchResultEntity { public long Id { get; set; } public long TaskId { get; set; } public BatchTaskEntity Task { get; set; } = null!; public int RowNumber { get; set; } public string OriginalOe { get; set; } = ""; public string? StandardizedOe { get; set; } public string Status { get; set; } = "Unmatched"; public int MatchCount { get; set; } public string CandidatesJson { get; set; } = "[]"; public string? Error { get; set; } }

public sealed class ResourceDb(DbContextOptions<ResourceDb> options) : DbContext(options)
{
 public DbSet<ProductEntity> Products => Set<ProductEntity>(); public DbSet<OeEntity> Oes => Set<OeEntity>(); public DbSet<ProductOeEntity> ProductOes => Set<ProductOeEntity>(); public DbSet<ProductImageEntity> Images => Set<ProductImageEntity>(); public DbSet<BrandEntity> Brands => Set<BrandEntity>(); public DbSet<CategoryEntity> Categories => Set<CategoryEntity>(); public DbSet<UserEntity> Users => Set<UserEntity>(); public DbSet<BatchTaskEntity> BatchTasks => Set<BatchTaskEntity>(); public DbSet<BatchResultEntity> BatchResults => Set<BatchResultEntity>();
 protected override void OnModelCreating(ModelBuilder b)
 {
  b.Entity<ProductEntity>().ToTable("Products").HasIndex(x=>x.Sku).IsUnique(); b.Entity<ProductEntity>().HasIndex(x=>x.Name); b.Entity<ProductEntity>().Property(x=>x.Sku).HasMaxLength(64); b.Entity<ProductEntity>().Property(x=>x.Name).HasMaxLength(200); b.Entity<ProductEntity>().Property(x=>x.Description).HasColumnType("nvarchar(max)");
  b.Entity<OeEntity>().ToTable("OECodes").HasIndex(x=>x.MatchKey).IsUnique(); b.Entity<OeEntity>().Property(x=>x.StandardValue).HasMaxLength(100); b.Entity<OeEntity>().Property(x=>x.MatchKey).HasMaxLength(100);
  b.Entity<ProductOeEntity>().ToTable("ProductOECodes").HasKey(x=>new{x.ProductId,x.OeId}); b.Entity<ProductOeEntity>().HasIndex(x=>x.OeId); b.Entity<ProductOeEntity>().Property(x=>x.OriginalValue).HasMaxLength(100);
  b.Entity<ProductImageEntity>().ToTable("ProductImages").HasIndex(x=>x.ProductId); b.Entity<ProductImageEntity>().Property(x=>x.Location).HasMaxLength(1000);
  b.Entity<BrandEntity>().ToTable("Brands").HasIndex(x=>x.Name).IsUnique(); b.Entity<CategoryEntity>().ToTable("Categories").HasIndex(x=>x.Name).IsUnique();
  b.Entity<UserEntity>().ToTable("Users").HasIndex(x=>x.Username).IsUnique(); b.Entity<BatchTaskEntity>().ToTable("BatchQueryTasks").HasIndex(x=>x.CreatedAtUtc); b.Entity<BatchResultEntity>().ToTable("BatchQueryResults").HasIndex(x=>new{x.TaskId,x.RowNumber}).IsUnique();
 }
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
 public static ProductDto Product(ProductEntity p) => new(p.Id,p.Sku,p.Name,p.Brand?.Name,p.Category?.Name,p.Description,p.IsActive,p.Oes.Select(x=>x.OriginalValue).Distinct().ToArray(),p.Images.OrderByDescending(x=>x.IsPrimary).ThenBy(x=>x.SortOrder).Select(x=>new ProductImageDto(x.Id,x.SourceType,x.Location,x.OriginalName,x.IsPrimary,x.SortOrder)).ToArray());
 public static BatchTaskDto Task(BatchTaskEntity t)=>new(t.Id,t.FileName,t.CreatedAtUtc,t.TotalRows,t.UniqueMatches,t.MultipleMatches,t.Unmatched,t.Errors);
}

public static class DatabaseInitializer
{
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
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Products_Sku' AND object_id=OBJECT_ID(N'dbo.Products')) CREATE UNIQUE INDEX IX_Products_Sku ON dbo.Products(Sku);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_OECodes_MatchKey' AND object_id=OBJECT_ID(N'dbo.OECodes')) CREATE UNIQUE INDEX IX_OECodes_MatchKey ON dbo.OECodes(MatchKey);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Brands_Name' AND object_id=OBJECT_ID(N'dbo.Brands')) CREATE UNIQUE INDEX IX_Brands_Name ON dbo.Brands(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Categories_Name' AND object_id=OBJECT_ID(N'dbo.Categories')) CREATE UNIQUE INDEX IX_Categories_Name ON dbo.Categories(Name);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_Users_Username' AND object_id=OBJECT_ID(N'dbo.Users')) CREATE UNIQUE INDEX IX_Users_Username ON dbo.Users(Username);
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_BatchQueryResults_TaskId_RowNumber' AND object_id=OBJECT_ID(N'dbo.BatchQueryResults')) CREATE UNIQUE INDEX IX_BatchQueryResults_TaskId_RowNumber ON dbo.BatchQueryResults(TaskId,RowNumber);");
  if(!await db.Users.AnyAsync(x=>x.Role=="Admin"&&x.IsActive))
  {
   if(string.IsNullOrWhiteSpace(c.AdminUser)||c.AdminPassword.Length<10)throw new InvalidOperationException("首次初始化至少需要 10 位管理员密码");
   db.Users.Add(new UserEntity{Username=c.AdminUser,PasswordHash=PasswordHasher.Hash(c.AdminPassword),Role="Admin"}); await db.SaveChangesAsync();
  }
 }
}

public static class DatabaseFactory
{
 public static string ConnectionString(ServerConfig c) { var b=new Microsoft.Data.SqlClient.SqlConnectionStringBuilder{DataSource=c.SqlServer,InitialCatalog=c.Database,UserID=c.DbUser,Password=c.DbPassword,IntegratedSecurity=string.IsNullOrWhiteSpace(c.DbUser),TrustServerCertificate=true,Encrypt=false,ConnectTimeout=8}; return b.ConnectionString; }
 public static ResourceDb Create(ServerConfig c) { var b=new DbContextOptionsBuilder<ResourceDb>().UseSqlServer(ConnectionString(c)); return new ResourceDb(b.Options); }
}
