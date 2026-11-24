using System.Collections.Concurrent;
using System.IO;
using System.Linq.Expressions;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.VisualBasic.FileIO;
using ProductResource.Contracts;

namespace ProductResource.Server.Services;

public sealed class ApiHost
{
 private WebApplication? _app;
 public async Task StartAsync(ServerConfig config)
 {
  if(_app is not null) return;
  const long maxUploadBytes=256L*1024*1024;
  var builder=WebApplication.CreateBuilder();
  // 为含有大量嵌入图片的产品导入模板放宽请求体和多部分表单上限。
  builder.WebHost.ConfigureKestrel(options=>options.Limits.MaxRequestBodySize=maxUploadBytes);
  builder.Services.Configure<FormOptions>(options=>options.MultipartBodyLengthLimit=maxUploadBytes);
  builder.WebHost.UseUrls(config.ListenUrl); builder.Services.AddCors(o=>o.AddDefaultPolicy(p=>p.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin())); builder.Services.AddSingleton(config); builder.Services.AddSingleton(new ConcurrentDictionary<string,(long Id,string Name,string Role)>()); builder.Services.AddScoped(_=>DatabaseFactory.Create(config));
  var app=builder.Build(); app.UseCors();
  app.Use(async(context,next)=>{var token=context.Request.Headers.Authorization.ToString().Replace("Bearer ","",StringComparison.OrdinalIgnoreCase).Trim();var sessions=context.RequestServices.GetRequiredService<ConcurrentDictionary<string,(long Id,string Name,string Role)>>();if(!sessions.TryGetValue(token,out var session)){await next();return;}using var audit=OperationAuditScope.Begin(new OperationAuditActor(session.Id,session.Name,context.Connection.RemoteIpAddress?.ToString()));await next();});
  app.Use(async(context,next)=>{var path=context.Request.Path.Value??"";var method=context.Request.Method;string? required=null;if(path.Equals("/api/products",StringComparison.OrdinalIgnoreCase)){var archive=context.Request.Query["view"]=="archive";required=method is "GET" or "HEAD"?(archive?"productArchive.view":"productSearch.view"):method switch{"POST"=>"productArchive.create",_=>null};}else if(path.Equals("/api/products/import",StringComparison.OrdinalIgnoreCase)&&method=="POST")required="productArchive.create";else if(path.StartsWith("/api/products/",StringComparison.OrdinalIgnoreCase)){if(method=="DELETE"&&path.Contains("/images/",StringComparison.OrdinalIgnoreCase))required="productArchive.edit";else if(path.EndsWith("/images",StringComparison.OrdinalIgnoreCase)||path.EndsWith("/image-url",StringComparison.OrdinalIgnoreCase))required=null;else if(path.EndsWith("/export",StringComparison.OrdinalIgnoreCase))required="productArchive.export";else required=method switch{"GET" or "HEAD"=>"productSearch.view","PUT"=>"productArchive.edit","DELETE"=>"productArchive.delete",_=>null};}else if(path.StartsWith("/api/dictionaries/",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/api/product-fields",StringComparison.OrdinalIgnoreCase)){if(!(path.Equals("/api/product-fields",StringComparison.OrdinalIgnoreCase)&&context.Request.Query["purpose"]=="search"))required=method switch{"GET" or "HEAD"=>"categoryArchive.view","POST"=>"categoryArchive.create","PUT"=>"categoryArchive.edit","DELETE"=>"categoryArchive.delete",_=>null};}if(path.StartsWith("/api/images/",StringComparison.OrdinalIgnoreCase)){var db=context.RequestServices.GetRequiredService<ResourceDb>();var actor=Auth(context.Request);if(actor is null){context.Response.StatusCode=401;return;}if(!await HasPermissionAsync(context.Request,db,"productSearch.view")&&!await HasPermissionAsync(context.Request,db,"productArchive.view")&&!await HasPermissionAsync(context.Request,db,"productArchive.create")&&!await HasPermissionAsync(context.Request,db,"productArchive.edit")){context.Response.StatusCode=403;return;}}if(path.StartsWith("/api/products/",StringComparison.OrdinalIgnoreCase)&&(path.EndsWith("/images",StringComparison.OrdinalIgnoreCase)||path.EndsWith("/image-url",StringComparison.OrdinalIgnoreCase))){var db=context.RequestServices.GetRequiredService<ResourceDb>();if(!await HasPermissionAsync(context.Request,db,"productArchive.create")&&!await HasPermissionAsync(context.Request,db,"productArchive.edit")){context.Response.StatusCode=403;return;}}if(required is not null){var db=context.RequestServices.GetRequiredService<ResourceDb>();if(!await HasPermissionAsync(context.Request,db,required)&&!await HasRelatedPermissionAsync(context.Request,db,required)){context.Response.StatusCode=401;if(Auth(context.Request)is not null)context.Response.StatusCode=403;return;}}await next();});
  app.Use(async(context,next)=>
  {
   var path=context.Request.Path.Value??"";
   if(!path.StartsWith("/api/development/",StringComparison.OrdinalIgnoreCase)){await next();return;}
   var method=context.Request.Method;string? permission=null;
    if(path.Equals("/api/development/records",StringComparison.OrdinalIgnoreCase))permission=method is "GET" or "HEAD"?"developmentArchive.view":method=="POST"?"developmentArchive.create":null;
    else if(path.Equals("/api/development/stage-owners",StringComparison.OrdinalIgnoreCase))permission="developmentArchive.view";
    else if(path.Equals("/api/development/sku-label",StringComparison.OrdinalIgnoreCase))permission=method is "GET" or "HEAD"?"developmentCategoryArchive.view":"developmentCategoryArchive.edit";
    else if(path.Contains("/milestones/",StringComparison.OrdinalIgnoreCase))permission="developmentArchive.edit";
    else if(path.StartsWith("/api/development/records/",StringComparison.OrdinalIgnoreCase))permission=path.Contains("/images/",StringComparison.OrdinalIgnoreCase)?"developmentArchive.edit":path.EndsWith("/images",StringComparison.OrdinalIgnoreCase)||path.EndsWith("/image-url",StringComparison.OrdinalIgnoreCase)?"developmentArchive.edit":method switch{"GET" or "HEAD"=>"developmentArchive.view","PUT"=>"developmentArchive.edit","DELETE"=>"developmentArchive.delete",_=>null};
   else if(path.StartsWith("/api/development/images/",StringComparison.OrdinalIgnoreCase))permission="developmentArchive.view";
   else if(path.StartsWith("/api/development/fields",StringComparison.OrdinalIgnoreCase))permission=method switch{"GET" or "HEAD"=>"developmentCategoryArchive.view","POST"=>"developmentCategoryArchive.create","PUT"=>"developmentCategoryArchive.edit","DELETE"=>"developmentCategoryArchive.delete",_=>null};
   var db=context.RequestServices.GetRequiredService<ResourceDb>();
   if(Auth(context.Request)is null){context.Response.StatusCode=401;return;}
   if(permission is not null&&!await HasPermissionAsync(context.Request,db,permission))
   {
     var fieldRead=permission=="developmentCategoryArchive.view"&&(await HasPermissionAsync(context.Request,db,"developmentArchive.view")||await HasPermissionAsync(context.Request,db,"developmentArchive.create")||await HasPermissionAsync(context.Request,db,"developmentArchive.edit"));
    if(!fieldRead){context.Response.StatusCode=403;return;}
   }
   await next();
  });
  app.Use(async(context,next)=>{var path=context.Request.Path.Value??"";if(path.Equals("/api/batch-query/export-fields",StringComparison.OrdinalIgnoreCase)){var db=context.RequestServices.GetRequiredService<ResourceDb>();if(!await HasPermissionAsync(context.Request,db,"batchQuery.configureExport")){context.Response.StatusCode=Auth(context.Request)is null?401:403;return;}}else if(path.StartsWith("/api/batch-query/",StringComparison.OrdinalIgnoreCase)&&path.EndsWith("/export",StringComparison.OrdinalIgnoreCase)){var db=context.RequestServices.GetRequiredService<ResourceDb>();if(!await HasPermissionAsync(context.Request,db,"batchQuery.export")){context.Response.StatusCode=Auth(context.Request)is null?401:403;return;}}else if(path.Equals("/api/batch-query",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/api/batch-query/",StringComparison.OrdinalIgnoreCase)){var db=context.RequestServices.GetRequiredService<ResourceDb>();if(!await HasPermissionAsync(context.Request,db,"batchQuery.view")){context.Response.StatusCode=Auth(context.Request)is null?401:403;return;}}await next();});
  app.MapGet("/health",()=>Results.Ok(new{status="ok"}));
  app.MapGet("/api/admin/operation-logs",QueryOperationLogsAsync);
  app.MapGet("/api/admin/operation-logs/{id:long}",GetOperationLogAsync);
  app.MapPost("/api/auth/login",async(HttpContext context,LoginRequest req,ResourceDb db,ConcurrentDictionary<string,(long Id,string Name,string Role)> sessions)=>{var u=await db.Users.Include(x=>x.AssignedRole).FirstOrDefaultAsync(x=>x.Username==req.Username&&x.IsActive);if(u is null||!PasswordHasher.Verify(req.Password,u.PasswordHash))return Results.Unauthorized();var token=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));var isRootAdmin=u.Username.Equals("admin",StringComparison.OrdinalIgnoreCase);var isAdmin=u.IsAdministrator||isRootAdmin;var roleName=u.AssignedRole?.Name??u.Role;sessions[token]=(u.Id,u.DisplayName,isAdmin?"Admin":roleName);db.OperationLogs.Add(new OperationLogEntity{OccurredAtUtc=DateTime.UtcNow,UserId=u.Id,Username=u.Username,DisplayName=u.DisplayName,IpAddress=context.Connection.RemoteIpAddress?.ToString(),Module="认证",ActionType="登录",ObjectType="UserEntity",ObjectId=u.Id.ToString(),ObjectName=u.Username,Summary=$"用户 {u.DisplayName} 登录成功"});await db.SaveChangesAsync();return Results.Ok(new LoginResponse(token,isAdmin?"管理员":roleName,u.DisplayName,EffectivePermissions(u),isAdmin,isRootAdmin));});
  app.MapPost("/api/auth/logout",(HttpRequest r,ConcurrentDictionary<string,(long Id,string Name,string Role)> s)=>{s.TryRemove(Token(r),out _);return Results.Ok();});
  MapDevelopmentEndpoints(app);
  app.MapGet("/api/products",async(HttpRequest r,ResourceDb db)=>{var a=Auth(r); if(a is null)return Results.Unauthorized(); var q=r.Query["q"].ToString().Trim();var oeTerms=OeQueryParser.Split(q).Select(x=>OeNormalizer.Normalize(x).Key).Where(x=>x.Length>0).Distinct().ToArray();var includeInactive=bool.TryParse(r.Query["includeInactive"],out var inactive)&&inactive; int page=int.TryParse(r.Query["page"],out var pg)?Math.Max(1,pg):1; int size=int.TryParse(r.Query["pageSize"],out var ps)?ps==0?0:new[]{20,50,100,200}.Contains(ps)?ps:20:20; var selected=(r.Query["fields"].ToString().Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries));if(selected.Length==0)selected=["sku","oe"];var customIds=selected.Where(x=>x.StartsWith("field:",StringComparison.Ordinal)&&long.TryParse(x.AsSpan(6),out _)).Select(x=>long.Parse(x.AsSpan(6))).ToArray();var query=db.Products.AsNoTracking().Where(x=>includeInactive||x.IsActive).Include(x=>x.Brand).Include(x=>x.Category).Include(x=>x.Oes).ThenInclude(x=>x.Oe).Include(x=>x.CustomerNumbers).ThenInclude(x=>x.CustomerNumber).Include(x=>x.Images).Include(x=>x.FieldValues).ThenInclude(x=>x.Field).AsQueryable(); if(q.Length>0){var pattern="%"+q+"%";var predicate=BuildProductSearchPredicate(pattern,selected,customIds,oeTerms);query=query.Where(predicate);} var total=await query.CountAsync(); var ordered=query.OrderBy(x=>x.Name);var items=size==0?await ordered.ToListAsync():await ordered.Skip((page-1)*size).Take(size).ToListAsync(); return Results.Ok(new ProductPageDto(total,page,size,items.Select(DtoMapper.Product).ToArray()));});
  app.MapGet("/api/products/{id:long}",async(long id,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();var p=await ProductQuery(db).FirstOrDefaultAsync(x=>x.Id==id);return p is null?Results.NotFound():Results.Ok(DtoMapper.Product(p));});
   app.MapPost("/api/products",async(ProductSaveRequest req,HttpRequest r,ResourceDb db)=>{var actor=Auth(r);if(actor is null)return Results.Unauthorized();var values=await ResolveFieldValuesAsync(db,req);var fieldError=await ValidateFieldValuesAsync(db,values);if(fieldError is not null)return Results.BadRequest(fieldError);var skuField=await db.ProductFields.FirstOrDefaultAsync(x=>x.SystemKey=="sku");if(skuField is null||!values.TryGetValue(skuField.Id,out var sku)||string.IsNullOrWhiteSpace(sku))return Results.BadRequest("SKU 字段不能为空");var nameField=await db.ProductFields.FirstOrDefaultAsync(x=>x.SystemKey=="name");var name=nameField is not null&&values.TryGetValue(nameField.Id,out var nameValue)?nameValue:sku;var now=DateTime.UtcNow;var e=new ProductEntity{Sku=sku.Trim(),Name=name.Trim(),IsActive=req.IsActive,CreatedAtUtc=now,UpdatedAtUtc=now,CreatedByUsername=actor.Value.Name,UpdatedByUsername=actor.Value.Name};AddOes(db,e,req.OeNumbers);AddCustomerNumbers(db,e,req.CustomerNumbers);db.Products.Add(e);await using var transaction=await db.Database.BeginTransactionAsync();try{await db.SaveChangesAsync();await SaveFieldValuesAsync(db,e,values);await db.SaveChangesAsync();await transaction.CommitAsync();}catch(DbUpdateException){await transaction.RollbackAsync();return Results.Conflict(new{error="SKU 已存在或字段值无效"});}return Results.Created($"/api/products/{e.Id}",DtoMapper.Product(await ProductQuery(db).FirstAsync(x=>x.Id==e.Id)));});
   app.MapPut("/api/products/{id:long}",async(long id,ProductSaveRequest req,HttpRequest r,ResourceDb db)=>
   {
    var actor=Auth(r);if(actor is null)return Results.Unauthorized();var values=await ResolveFieldValuesAsync(db,req);var fieldError=await ValidateFieldValuesAsync(db,values);if(fieldError is not null)return Results.BadRequest(fieldError);
    var e=await db.Products.Include(x=>x.Brand).Include(x=>x.Oes).ThenInclude(x=>x.Oe).Include(x=>x.CustomerNumbers).ThenInclude(x=>x.CustomerNumber).Include(x=>x.FieldValues).ThenInclude(x=>x.Field).FirstOrDefaultAsync(x=>x.Id==id);if(e is null)return Results.NotFound();
    var fields=await db.ProductFields.ToDictionaryAsync(x=>x.Id);var before=new Dictionary<string,object?>(StringComparer.Ordinal);var after=new Dictionary<string,object?>(StringComparer.Ordinal);var skuField=fields.Values.FirstOrDefault(x=>x.SystemKey=="sku");if(skuField is null||!values.TryGetValue(skuField.Id,out var sku)||string.IsNullOrWhiteSpace(sku))return Results.BadRequest("SKU 字段不能为空");var nameField=fields.Values.FirstOrDefault(x=>x.SystemKey=="name");var name=nameField is not null&&values.TryGetValue(nameField.Id,out var nameValue)?nameValue:sku;
    var oldFieldValues=e.FieldValues.ToDictionary(x=>x.FieldId,x=>x);var oldActive=e.IsActive;
    foreach(var field in fields.Values.Where(x=>x.IsActive)){var current=oldFieldValues.GetValueOrDefault(field.Id);var fallback=field.SystemKey switch{"sku"=>e.Sku,"name"=>e.Name,"description"=>e.Description,"brand"=>e.Brand?.Name,_=>""};var oldValue=current?.Value??fallback??"";var newValue=values.TryGetValue(field.Id,out var raw)?(raw??"").Trim():oldValue;if(string.Equals(oldValue,newValue,StringComparison.Ordinal))continue;before[field.Name]=string.IsNullOrEmpty(oldValue)?null:oldValue;after[field.Name]=string.IsNullOrEmpty(newValue)?null:newValue;if(string.IsNullOrEmpty(newValue)){if(current is not null)db.ProductFieldValues.Remove(current);continue;}if(current is null)db.ProductFieldValues.Add(new ProductFieldValueEntity{ProductId=e.Id,FieldId=field.Id,Value=newValue});else current.Value=newValue;}
    e.Sku=sku.Trim();e.Name=name.Trim();e.IsActive=req.IsActive;var descriptionField=fields.Values.FirstOrDefault(x=>x.SystemKey=="description");if(descriptionField is not null)e.Description=values.TryGetValue(descriptionField.Id,out var description)?string.IsNullOrWhiteSpace(description)?null:description.Trim():e.Description;var brandField=fields.Values.FirstOrDefault(x=>x.SystemKey=="brand");if(brandField is not null&&values.TryGetValue(brandField.Id,out var brandName)){e.BrandId=string.IsNullOrWhiteSpace(brandName)?null:await db.Brands.Where(brand=>brand.Name==brandName.Trim()&&brand.IsActive).Select(brand=>(long?)brand.Id).FirstOrDefaultAsync();}if(oldActive!=req.IsActive){before["档案状态"]=oldActive?"启用":"停用";after["档案状态"]=req.IsActive?"启用":"停用";}
    var newOes=NormalizeProductNumbers(req.OeNumbers);var oldOes=e.Oes.ToDictionary(link=>link.Oe.MatchKey,StringComparer.Ordinal);if(!ProductNumbersEqual(oldOes.Select(pair=>(pair.Key,pair.Value.OriginalValue)),newOes)){before["OE号"]=string.Join("；",oldOes.Values.Select(link=>link.OriginalValue));after["OE号"]=string.Join("；",newOes.Values);}
    var newCustomers=NormalizeProductNumbers(req.CustomerNumbers);var oldCustomers=e.CustomerNumbers.ToDictionary(link=>link.CustomerNumber.MatchKey,StringComparer.Ordinal);if(!ProductNumbersEqual(oldCustomers.Select(pair=>(pair.Key,pair.Value.OriginalValue)),newCustomers)){before["客户号"]=string.Join("；",oldCustomers.Values.Select(link=>link.OriginalValue));after["客户号"]=string.Join("；",newCustomers.Values);}
    var dataChanged=before.Count>0;if(dataChanged){e.UpdatedAtUtc=DateTime.UtcNow;e.UpdatedByUsername=actor.Value.Name;}var auditActor=new OperationAuditActor(actor.Value.Id,actor.Value.Name,r.HttpContext.Connection.RemoteIpAddress?.ToString()){Username=await db.Users.Where(user=>user.Id==actor.Value.Id).Select(user=>user.Username).FirstOrDefaultAsync()};Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction=null;
     try{if(dataChanged)transaction=await db.Database.BeginTransactionAsync();using(OperationAuditScope.Suppress()){await ApplyProductOesAsync(db,e,oldOes,newOes);await ApplyProductCustomersAsync(db,e,oldCustomers,newCustomers);if(dataChanged){await db.SaveChangesAsync();await RemoveUnusedProductNumbersAsync(db,oldOes.Values.Select(x=>x.OeId),oldCustomers.Values.Select(x=>x.CustomerNumberId));db.OperationLogs.Add(CreateProductChangeLog(auditActor,id,e.Sku,before,after));await db.SaveChangesAsync();}}if(transaction is not null)await transaction.CommitAsync();}
    catch(DbUpdateException){if(transaction is not null)await transaction.RollbackAsync();return Results.Conflict(new{error="SKU 已存在或字段值无效"});}catch{if(transaction is not null)await transaction.RollbackAsync();throw;}finally{if(transaction is not null)await transaction.DisposeAsync();}
    return Results.Ok(DtoMapper.Product(await ProductQuery(db).FirstAsync(x=>x.Id==id)));
   });
   app.MapDelete("/api/products/{id:long}",DeleteProductAsync);
   app.MapPost("/api/products/{id:long}/images",async(long id,HttpRequest r,ResourceDb db,ServerConfig c)=>{if(Auth(r)is null)return Results.Unauthorized();var p=await db.Products.FindAsync(id);if(p is null)return Results.NotFound();var f=r.Form.Files.FirstOrDefault();if(f is null||f.Length==0)return Results.BadRequest("缺少图片文件");var ext=Path.GetExtension(f.FileName).ToLowerInvariant();if(ext is not(".jpg" or ".jpeg" or ".png" or ".webp"))return Results.BadRequest("只支持 JPG、PNG、WEBP");var dir=Path.Combine(c.NasPath,DateTime.UtcNow.ToString("yyyy"),DateTime.UtcNow.ToString("MM"));Directory.CreateDirectory(dir);var name=Guid.NewGuid()+ext;var path=Path.Combine(dir,name);await using(var fs=File.Create(path))await f.CopyToAsync(fs);var image=new ProductImageEntity{ProductId=id,Product=p,SourceType="Nas",Location=Path.GetRelativePath(c.NasPath,path),OriginalName=Path.GetFileName(f.FileName),ContentType=f.ContentType,FileSize=f.Length,IsPrimary=!await db.Images.AnyAsync(x=>x.ProductId==id)};db.Images.Add(image);await db.SaveChangesAsync();return Results.Ok(new ProductImageDto(image.Id,image.SourceType,image.Location,image.OriginalName,image.IsPrimary,image.SortOrder));}).DisableAntiforgery();
  app.MapPost("/api/products/{id:long}/images/sku",UploadProductImageBySkuAsync).DisableAntiforgery();
  app.MapPost("/api/products/{id:long}/image-url",async(long id,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();var dto=await r.ReadFromJsonAsync<Dictionary<string,string>>();if(!db.Products.Any(x=>x.Id==id)||!Uri.TryCreate(dto?.GetValueOrDefault("url"),UriKind.Absolute,out var uri)||uri.Scheme is not("http" or "https"))return Results.BadRequest("产品或图片 URL 无效");var owner=await db.Products.FindAsync(id);if(owner is null)return Results.NotFound();var img=new ProductImageEntity{ProductId=id,Product=owner,SourceType="Url",Location=uri.ToString(),OriginalName=uri.Host,IsPrimary=!await db.Images.AnyAsync(x=>x.ProductId==id)};db.Images.Add(img);await db.SaveChangesAsync();return Results.Ok(img.Id);});
  app.MapDelete("/api/products/{productId:long}/images/{imageId:long}",DeleteProductImageAsync);
  app.MapGet("/api/images/{id:long}",async(long id,HttpRequest r,ResourceDb db,ServerConfig c)=>{if(Auth(r)is null)return Results.Unauthorized();var i=await db.Images.FindAsync(id);if(i is null)return Results.NotFound();if(i.SourceType=="Url")return Results.Redirect(i.Location);var root=Path.GetFullPath(c.NasPath);var path=Path.GetFullPath(Path.Combine(root,i.Location));if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return Results.NotFound("图片文件不存在或 NAS 不可用");return Results.File(path,i.ContentType??"application/octet-stream");});
  app.MapGet("/api/dictionaries/{kind}",async(string kind,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();return kind.ToLowerInvariant() switch{"brands"=>Results.Ok(await db.Brands.Where(x=>x.IsActive).Select(x=>new DictionaryItemDto(x.Id,x.Name,x.IsActive)).ToListAsync()),"categories"=>Results.Ok(await db.Categories.Where(x=>x.IsActive).Select(x=>new DictionaryItemDto(x.Id,x.Name,x.IsActive)).ToListAsync()),_=>Results.NotFound()};});
  app.MapPost("/api/dictionaries/{kind}",async(string kind,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var body=await r.ReadFromJsonAsync<Dictionary<string,string>>();var name=body?.GetValueOrDefault("name")?.Trim();if(string.IsNullOrWhiteSpace(name))return Results.BadRequest("名称不能为空");if(kind.Equals("brands",StringComparison.OrdinalIgnoreCase)){var x=new BrandEntity{Name=name};db.Brands.Add(x);await db.SaveChangesAsync();return Results.Ok(new DictionaryItemDto(x.Id,x.Name,true));}if(kind.Equals("categories",StringComparison.OrdinalIgnoreCase)){var x=new CategoryEntity{Name=name};db.Categories.Add(x);await db.SaveChangesAsync();return Results.Ok(new DictionaryItemDto(x.Id,x.Name,true));}return Results.NotFound();});
  app.MapGet("/api/product-fields",async(HttpRequest r,ResourceDb db)=>{var actor=Auth(r);if(actor is null)return Results.Unauthorized();var searchPurpose=r.Query["purpose"]=="search";if(searchPurpose){if(!await HasPermissionAsync(r,db,"productSearch.view")&&!await HasPermissionAsync(r,db,"productArchive.view"))return Results.StatusCode(403);}else if(!await HasPermissionAsync(r,db,"categoryArchive.view")&&!await HasPermissionAsync(r,db,"productArchive.create")&&!await HasPermissionAsync(r,db,"productArchive.edit"))return Results.StatusCode(403);var fields=await db.ProductFields.Include(x=>x.Options).OrderBy(x=>x.Id).ToListAsync();if(searchPurpose)fields=fields.Where(x=>x.IsActive).ToList();return Results.Ok(fields.Select(x=>new ProductFieldDto(x.Id,x.Name,x.Type,x.IsActive,x.Options.Select(o=>new DictionaryItemDto(o.Id,o.Name,o.IsActive)).ToArray(),x.SystemKey)));});
  app.MapPost("/api/product-fields",async(CreateProductFieldRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var name=req.Name.Trim();if(name.Length==0||req.Type is not("Text" or "Select"))return Results.BadRequest("字段名称不能为空，类型必须是文本或下拉选项");var field=new ProductFieldEntity{Name=name,Type=req.Type};db.ProductFields.Add(field);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("字段名称已存在");}return Results.Ok(new ProductFieldDto(field.Id,field.Name,field.Type,field.IsActive,[]));});
  app.MapPost("/api/product-fields/{id:long}/options",async(long id,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var body=await r.ReadFromJsonAsync<Dictionary<string,string>>();var name=body?.GetValueOrDefault("name")?.Trim();var field=await db.ProductFields.FindAsync(id);if(field is null||field.Type!="Select"||string.IsNullOrWhiteSpace(name))return Results.BadRequest("下拉字段或选项名称无效");var option=new ProductFieldOptionEntity{FieldId=id,Name=name};db.ProductFieldOptions.Add(option);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("选项已存在");}return Results.Ok(new DictionaryItemDto(option.Id,option.Name,true));});
  app.MapPut("/api/product-fields/{id:long}",async(long id,UpdateProductFieldRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var field=await db.ProductFields.FindAsync(id);if(field is null)return Results.NotFound();var name=req.Name.Trim();if(name.Length==0)return Results.BadRequest("字段名称不能为空");if(field.SystemKey=="sku"&&!req.IsActive)return Results.BadRequest("SKU 字段不能停用");field.Name=name;field.IsActive=req.IsActive;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("字段名称已存在");}return Results.Ok();});
  app.MapDelete("/api/product-fields/{id:long}",DeleteProductFieldAsync);
  app.MapPut("/api/product-fields/{id:long}/options/{optionId:long}",async(long id,long optionId,UpdateProductFieldOptionRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var option=await db.ProductFieldOptions.FirstOrDefaultAsync(x=>x.Id==optionId&&x.FieldId==id);if(option is null)return Results.NotFound();if(string.IsNullOrWhiteSpace(req.Name))return Results.BadRequest("选项名称不能为空");if(await db.ProductFieldValues.AnyAsync(x=>x.FieldId==id&&x.Value==option.Name)&&req.Name!=option.Name)return Results.Conflict("该选项正在被产品使用，不能改名");option.Name=req.Name.Trim();option.IsActive=req.IsActive;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("选项名称已存在");}return Results.Ok();});
  app.MapDelete("/api/product-fields/{id:long}/options/{optionId:long}",async(long id,long optionId,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var option=await db.ProductFieldOptions.FirstOrDefaultAsync(x=>x.Id==optionId&&x.FieldId==id);if(option is null)return Results.NotFound();if(await db.ProductFieldValues.AnyAsync(x=>x.FieldId==id&&x.Value==option.Name))return Results.Conflict("该选项正在被产品使用，不能删除");db.ProductFieldOptions.Remove(option);await db.SaveChangesAsync();return Results.NoContent();});
  app.MapPost("/api/auth/change-password",async(ChangePasswordRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();if(req.NewPassword.Length<10)return Results.BadRequest("新密码至少 10 位");var u=await db.Users.FindAsync(a.Value.Id);if(u is null||!PasswordHasher.Verify(req.CurrentPassword,u.PasswordHash))return Results.BadRequest("当前密码不正确");u.PasswordHash=PasswordHasher.Hash(req.NewPassword);await db.SaveChangesAsync();return Results.Ok();});
  app.MapGet("/api/roles",async(HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);return Results.Ok((await db.Roles.OrderBy(x=>x.Name).ToListAsync()).Select(ToRoleDto));});
  app.MapPost("/api/roles",async(CreateRoleRequest req,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var name=req.Name.Trim();if(name.Length is 0 or >100)return Results.BadRequest("角色名称需为 1 到 100 个字符");var role=new RoleEntity{Name=name,PermissionsJson="[]"};db.Roles.Add(role);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("角色名称已存在");}return Results.Ok(ToRoleDto(role));});
  app.MapPut("/api/roles/{id:long}",async(long id,UpdateRoleRequest req,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var role=await db.Roles.FindAsync(id);if(role is null)return Results.NotFound();var name=req.Name.Trim();if(name.Length is 0 or >100)return Results.BadRequest("角色名称需为 1 到 100 个字符");role.Name=name;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("角色名称已存在");}return Results.Ok(ToRoleDto(role));});
  app.MapDelete("/api/roles/{id:long}",async(long id,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var role=await db.Roles.FindAsync(id);if(role is null)return Results.NotFound();if(await db.Users.AnyAsync(x=>x.RoleId==id))return Results.Conflict("该角色仍分配给用户，不能删除");db.Roles.Remove(role);await db.SaveChangesAsync();return Results.NoContent();});
  app.MapPut("/api/roles/{id:long}/permissions",async(long id,RolePermissionsRequest req,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var role=await db.Roles.FindAsync(id);if(role is null)return Results.NotFound();if(req.Permissions.Except(AllPermissions(),StringComparer.Ordinal).Any())return Results.BadRequest("权限项无效");role.PermissionsJson=JsonSerializer.Serialize(req.Permissions.Distinct(StringComparer.Ordinal));await db.SaveChangesAsync();return Results.Ok(ToRoleDto(role));});
  app.MapPost("/api/users",async(CreateUserRequest req,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var username=req.Username.Trim();var displayName=req.DisplayName.Trim();if(!System.Text.RegularExpressions.Regex.IsMatch(username,@"^[A-Za-z0-9]+$")||displayName.Length==0||displayName.Length>200||req.Password.Length<10)return Results.BadRequest("用户编码仅允许字母或数字；显示名称不能为空；密码至少 10 位");if(await db.Users.AnyAsync(x=>x.Username==username))return Results.Conflict("用户编码已存在");var role=await db.Roles.FindAsync(req.RoleId);if(role is null)return Results.BadRequest("请选择有效角色");var user=new UserEntity{Username=username,DisplayName=displayName,PasswordHash=PasswordHasher.Hash(req.Password),Role=role.Name,RoleId=role.Id,PermissionsJson="[]"};db.Users.Add(user);await db.SaveChangesAsync();return Results.Ok(await ToUserDtoAsync(db,user));});
  app.MapGet("/api/users",async(HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);return Results.Ok((await db.Users.Include(x=>x.AssignedRole).OrderBy(x=>x.Username).ToListAsync()).Select(ToUserDto));});
  app.MapPut("/api/users/{id:long}/permissions",async(long id,UserPermissionsRequest req,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var u=await db.Users.Include(x=>x.AssignedRole).FirstOrDefaultAsync(x=>x.Id==id);if(u is null)return Results.NotFound();if(u.Username.Equals("admin",StringComparison.OrdinalIgnoreCase))return Results.BadRequest("内置 admin 的管理员权限不可修改");if(req.Permissions.Except(AllPermissions(),StringComparer.Ordinal).Any())return Results.BadRequest("权限项无效");u.PermissionsJson=JsonSerializer.Serialize(req.Permissions.Distinct(StringComparer.Ordinal));await db.SaveChangesAsync();return Results.Ok(ToUserDto(u));});
  app.MapPut("/api/users/{id:long}/profile",async(long id,UpdateUserRequest req,HttpRequest r,ResourceDb db,ConcurrentDictionary<string,(long Id,string Name,string Role)> sessions)=>{var actor=Auth(r);if(actor is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var user=await db.Users.Include(x=>x.AssignedRole).FirstOrDefaultAsync(x=>x.Id==id);if(user is null)return Results.NotFound();if(user.Username.Equals("admin",StringComparison.OrdinalIgnoreCase))return Results.BadRequest("内置 admin 的用户编码、显示名称和角色不可修改");var code=req.Username.Trim();var display=req.DisplayName.Trim();if(!System.Text.RegularExpressions.Regex.IsMatch(code,@"^[A-Za-z0-9]+$")||display.Length is 0 or >200)return Results.BadRequest("用户编码仅允许字母或数字；显示名称不能为空");if(await db.Users.AnyAsync(x=>x.Id!=id&&x.Username==code))return Results.Conflict("用户编码已存在");if(!string.IsNullOrWhiteSpace(req.NewPassword)&&req.NewPassword.Length<10)return Results.BadRequest("新密码至少 10 位");var role=await db.Roles.FindAsync(req.RoleId);if(role is null)return Results.BadRequest("请选择有效角色");var changed=user.Username!=code||user.DisplayName!=display||user.RoleId!=role.Id||!string.IsNullOrWhiteSpace(req.NewPassword);user.Username=code;user.DisplayName=display;user.Role=role.Name;user.RoleId=role.Id;if(!string.IsNullOrWhiteSpace(req.NewPassword))user.PasswordHash=PasswordHasher.Hash(req.NewPassword);await db.SaveChangesAsync();if(changed)foreach(var entry in sessions.Where(x=>x.Value.Id==id))sessions.TryRemove(entry.Key,out _);return Results.Ok(ToUserDto(user));});
  app.MapPut("/api/users/{id:long}",async(long id,UpdateUserRequest req,HttpRequest r,ResourceDb db,ConcurrentDictionary<string,(long Id,string Name,string Role)> sessions)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();if(a.Value.Role!="Admin")return Results.StatusCode(403);var u=await db.Users.FindAsync(id);if(u is null)return Results.NotFound();if(u.Username.Equals("admin",StringComparison.OrdinalIgnoreCase))return Results.BadRequest("内置 admin 的用户名不可修改");var username=req.Username.Trim();if(username.Length==0)return Results.BadRequest("用户名不能为空");if(await db.Users.AnyAsync(x=>x.Id!=id&&x.Username==username))return Results.Conflict("用户名已存在");if(!string.IsNullOrWhiteSpace(req.NewPassword)&&req.NewPassword.Length<10)return Results.BadRequest("新密码至少 10 位");var changed=!string.Equals(u.Username,username,StringComparison.Ordinal)||!string.IsNullOrWhiteSpace(req.NewPassword);u.Username=username;if(!string.IsNullOrWhiteSpace(req.NewPassword))u.PasswordHash=PasswordHasher.Hash(req.NewPassword);await db.SaveChangesAsync();if(changed)foreach(var session in sessions.Where(x=>x.Value.Id==id))sessions.TryRemove(session.Key,out _);return Results.Ok(ToUserDto(u));});
  app.MapPut("/api/users/{id:long}/password",async(long id,HttpRequest r,ResourceDb db)=>{if(Auth(r)is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var body=await r.ReadFromJsonAsync<Dictionary<string,string>>();var password=body?.GetValueOrDefault("newPassword")??"";var u=await db.Users.FindAsync(id);if(u is null)return Results.NotFound();if(password.Length<10)return Results.BadRequest("新密码至少 10 位");u.PasswordHash=PasswordHasher.Hash(password);await db.SaveChangesAsync();return Results.Ok();});
  app.MapPut("/api/users/{id:long}/status",async(long id,HttpRequest r,ResourceDb db,ConcurrentDictionary<string,(long Id,string Name,string Role)> sessions)=>{var actor=Auth(r);if(actor is null)return Results.Unauthorized();if(!await IsAdministratorAsync(r,db))return Results.StatusCode(403);var body=await r.ReadFromJsonAsync<Dictionary<string,bool>>();var active=body?.GetValueOrDefault("isActive")??false;var user=await db.Users.Include(x=>x.AssignedRole).FirstOrDefaultAsync(x=>x.Id==id);if(user is null)return Results.NotFound();if(user.Username.Equals("admin",StringComparison.OrdinalIgnoreCase))return Results.BadRequest("内置 admin 不可停用");if(!active&&user.Id==actor.Value.Id)return Results.BadRequest("不能停用当前登录的管理员账号");user.IsActive=active;await db.SaveChangesAsync();if(!active)foreach(var entry in sessions.Where(x=>x.Value.Id==id))sessions.TryRemove(entry.Key,out _);return Results.Ok(ToUserDto(user));});
  // 宽度只写入当前登录用户，保留隐藏列的历史宽度。
   app.MapGet("/api/me/product-list-widths",async(HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var dev=r.Query["scope"]=="development";return Results.Ok(new ProductColumnWidthsDto(JsonSerializer.Deserialize<Dictionary<string,double>>(dev?user.DevelopmentListWidthsJson:user.ProductListWidthsJson)??new()));});
   app.MapPut("/api/me/product-list-widths",async(ProductColumnWidthsDto req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var dev=r.Query["scope"]=="development";var allowed=(await ListColumnsAsync(db,dev)).Select(x=>x.Key).Append("image").ToHashSet();if(req.Widths is null||req.Widths.Any(x=>!allowed.Contains(x.Key)||!double.IsFinite(x.Value)||x.Value<40||x.Value>3000))return Results.BadRequest("列宽必须在 40 到 3000 像素之间");var widths=JsonSerializer.Deserialize<Dictionary<string,double>>(dev?user.DevelopmentListWidthsJson:user.ProductListWidthsJson)??new();foreach(var item in req.Widths)widths[item.Key]=item.Value;if(dev)user.DevelopmentListWidthsJson=JsonSerializer.Serialize(widths);else user.ProductListWidthsJson=JsonSerializer.Serialize(widths);await db.SaveChangesAsync();return Results.NoContent();});
  app.MapGet("/api/me/search-fields",async(HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var available=await SearchFieldKeysAsync(db);var saved=JsonSerializer.Deserialize<string[]?>(user.SearchFieldsJson);if(saved is null){var fields=await db.ProductFields.Where(x=>x.IsActive&&x.SystemKey=="sku").Select(x=>x.Id).ToArrayAsync();saved=["oe","customer",..fields.Select(x=>"field:"+x)];}return Results.Ok(new SearchFieldSettingsDto(saved.Intersect(available,StringComparer.Ordinal).Distinct(StringComparer.Ordinal).ToArray()));});
  app.MapPut("/api/me/search-fields",async(SearchFieldSettingsDto req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var available=await SearchFieldKeysAsync(db);var selected=req.SelectedFields.Distinct(StringComparer.Ordinal).ToArray();if(selected.Except(available,StringComparer.Ordinal).Any())return Results.BadRequest("搜索字段中包含无效或已停用字段");user.SearchFieldsJson=JsonSerializer.Serialize(selected);await db.SaveChangesAsync();return Results.Ok(new SearchFieldSettingsDto(selected));});
   app.MapGet("/api/me/product-list-columns",async(HttpRequest r,ResourceDb db)=>
   {
    var actor=Auth(r);if(actor is null)return Results.Unauthorized();var user=await db.Users.FindAsync(actor.Value.Id);if(user is null)return Results.Unauthorized();var dev=r.Query["scope"]=="development";var available=await ListColumnsAsync(db,dev);var selected=JsonSerializer.Deserialize<string[]>(dev?user.DevelopmentListColumnsJson:user.ProductListColumnsJson)??[];
    if(dev)
    {
     var milestoneKeys=(await db.DevelopmentFields.AsNoTracking().Where(field=>field.Type=="Milestone").Select(field=>"field:"+field.Id).ToArrayAsync()).ToHashSet(StringComparer.Ordinal);var migrated=new List<string>();var insertedStage=false;
     foreach(var key in selected){if(milestoneKeys.Contains(key)){if(!insertedStage){migrated.Add("developmentStage");insertedStage=true;}}else migrated.Add(key);}
     if(!migrated.SequenceEqual(selected,StringComparer.Ordinal)){selected=migrated.ToArray();user.DevelopmentListColumnsJson=JsonSerializer.Serialize(selected);await db.SaveChangesAsync();}
    }
    if(selected.Length==0)selected=dev?["sku","developmentStage"]:["sku","oe"];selected=selected.Intersect(available.Select(column=>column.Key),StringComparer.Ordinal).ToArray();if(selected.Length==0)selected=dev?["sku","developmentStage"]:available.Select(column=>column.Key).Take(2).ToArray();return Results.Ok(new ProductListSettingsDto(available,selected));
   });
   app.MapPut("/api/me/product-list-columns",async(UpdateProductListSettingsRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var dev=r.Query["scope"]=="development";var available=await ListColumnsAsync(db,dev);var selected=req.SelectedColumns.Distinct(StringComparer.Ordinal).ToArray();if(selected.Length==0)return Results.BadRequest("至少选择一列");if(selected.Except(available.Select(x=>x.Key),StringComparer.Ordinal).Any())return Results.BadRequest("列表列配置包含无效或已停用字段");if(dev)user.DevelopmentListColumnsJson=JsonSerializer.Serialize(selected);else user.ProductListColumnsJson=JsonSerializer.Serialize(selected);await db.SaveChangesAsync();return Results.Ok(new ProductListSettingsDto(available,selected));});
   app.MapPut("/api/me/product-list-columns/order",async(UpdateProductListOrderRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();var dev=r.Query["scope"]=="development";var available=(await ListColumnsAsync(db,dev)).Select(x=>x.Key).ToHashSet(StringComparer.Ordinal);var ordered=req.OrderedColumns.Distinct(StringComparer.Ordinal).ToArray();if(ordered.Length==0||ordered.Except(available,StringComparer.Ordinal).Any())return Results.BadRequest("列表顺序包含无效列");var selected=ProductListColumnOrder.DistinctInOrder(ordered);if(dev)user.DevelopmentListColumnsJson=JsonSerializer.Serialize(selected);else user.ProductListColumnsJson=JsonSerializer.Serialize(selected);await db.SaveChangesAsync();return Results.Ok(new ProductListSettingsDto(await ListColumnsAsync(db,dev),selected));});
  app.MapGet("/api/me/product-page-settings",async(HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var user=await db.Users.FindAsync(a.Value.Id);return user is null?Results.Unauthorized():Results.Ok(new ProductPageSettingsDto(user.SearchPageSize,user.ArchivePageSize));});
  app.MapPut("/api/me/product-page-settings",async(UpdateProductPageSettingsRequest req,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();if(!new[]{0,20,50,100,200}.Contains(req.SearchPageSize)||!new[]{0,20,50,100,200}.Contains(req.ArchivePageSize))return Results.BadRequest("每页数量只能选择 20、50、100、200 或全部");var user=await db.Users.FindAsync(a.Value.Id);if(user is null)return Results.Unauthorized();user.SearchPageSize=req.SearchPageSize;user.ArchivePageSize=req.ArchivePageSize;await db.SaveChangesAsync();return Results.Ok(new ProductPageSettingsDto(user.SearchPageSize,user.ArchivePageSize));});
  app.MapGet("/api/me/batch-query-settings",async(HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(http,db,"batchQuery.view"))return Results.StatusCode(403);var user=await db.Users.FindAsync(actor.Value.Id);return user is null?Results.Unauthorized():Results.Ok(new BatchQuerySettingsDto(user.BatchFuzzyMatchEnabled,user.BatchFuzzyMatchThreshold));});
  app.MapPut("/api/me/batch-query-settings",async(UpdateBatchQuerySettingsRequest request,HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(http,db,"batchQuery.view"))return Results.StatusCode(403);if(request.FuzzyMatchThreshold is <0 or >100)return Results.BadRequest("模糊匹配阈值必须在 0% 到 100% 之间");var user=await db.Users.FindAsync(actor.Value.Id);if(user is null)return Results.Unauthorized();user.BatchFuzzyMatchEnabled=request.FuzzyMatchEnabled;user.BatchFuzzyMatchThreshold=request.FuzzyMatchThreshold;await db.SaveChangesAsync();return Results.Ok(new BatchQuerySettingsDto(user.BatchFuzzyMatchEnabled,user.BatchFuzzyMatchThreshold));});
  app.MapGet("/api/numbering",async(HttpRequest request,ResourceDb db)=>{var actor=Auth(request);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(request,db,"numbering.view"))return Results.StatusCode(403);var page=int.TryParse(request.Query["page"],out var p)?Math.Max(1,p):1;var size=int.TryParse(request.Query["pageSize"],out var s)?s==0?0:new[]{20,50,100,200}.Contains(s)?s:20:20;var query=db.NumberRecords.AsNoTracking().Where(x=>x.IsSaved).OrderByDescending(x=>x.CreatedAtUtc);var total=await query.CountAsync();var rows=size==0?await query.ToListAsync():await query.Skip((page-1)*size).Take(size).ToListAsync();return Results.Ok(new NumberPageDto(total,page,size,rows.Select(x=>new NumberRecordDto(x.Id,x.Number,x.UserDisplayName,x.Remark,x.CreatedAtUtc)).ToArray()));});
  app.MapPost("/api/numbering/allocate",async(HttpRequest request,ResourceDb db)=>{var actor=Auth(request);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(request,db,"numbering.create"))return Results.StatusCode(403);var user=await db.Users.FindAsync(actor.Value.Id);if(user is null)return Results.Unauthorized();var localNow=DateTime.Now;var dateKey=localNow.ToString("yyMMdd");await using var tx=await db.Database.BeginTransactionAsync();var resource="KFD:"+dateKey;await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @lockResult int; EXEC @lockResult=sys.sp_getapplock @Resource={resource},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; IF @lockResult<0 THROW 51000,'取号锁定失败',1;");var last=await db.NumberRecords.Where(x=>x.DateKey==dateKey).Select(x=>(int?)x.Sequence).MaxAsync()??0;if(last>=99)return Results.Conflict("当天号码已用完（最多 99 个）");var sequence=last+1;var entity=new NumberRecordEntity{Number=$"KFD{dateKey}{sequence:00}",DateKey=dateKey,Sequence=sequence,UserId=user.Id,UserDisplayName=user.DisplayName,CreatedAtUtc=DateTime.UtcNow,Remark="",IsSaved=false};db.NumberRecords.Add(entity);await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(new NumberAllocationDto(entity.Id,entity.Number,entity.CreatedAtUtc));});
  app.MapPost("/api/numbering/records",async(SaveNumberRequest request,HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(http,db,"numbering.create"))return Results.StatusCode(403);if(request.Remark.Length>1000)return Results.BadRequest("备注不能超过 1000 个字符");var record=await db.NumberRecords.FirstOrDefaultAsync(x=>x.Id==request.Id&&x.UserId==actor.Value.Id&&!x.IsSaved);if(record is null)return Results.NotFound();record.Remark=request.Remark.Trim();record.IsSaved=true;await db.SaveChangesAsync();return Results.Ok(new NumberRecordDto(record.Id,record.Number,record.UserDisplayName,record.Remark,record.CreatedAtUtc));});
  app.MapGet("/api/batch-query/export-fields",async(ResourceDb db)=>Results.Ok(await BatchQueryOperations.GetExportFieldsAsync(db)));
  app.MapPut("/api/batch-query/export-fields",async(UpdateBatchExportFieldsRequest request,HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();if(!await HasPermissionAsync(http,db,"batchQuery.configureExport"))return Results.StatusCode(403);var available=await BatchQueryOperations.GetAvailableExportFieldsAsync(db);var selected=request.SelectedFields.Distinct(StringComparer.Ordinal).ToArray();if(selected.Length==0)return Results.BadRequest("至少选择一个候选产品字段");if(selected.Except(available.Select(field=>field.Key),StringComparer.Ordinal).Any())return Results.BadRequest("导出字段包含无效或已停用字段");var setting=await db.ApplicationSettings.FirstOrDefaultAsync(value=>value.Key=="BatchQueryExportFields");if(setting is null){setting=new ApplicationSettingEntity{Key="BatchQueryExportFields"};db.ApplicationSettings.Add(setting);}setting.Value=JsonSerializer.Serialize(selected);await db.SaveChangesAsync();return Results.Ok(await BatchQueryOperations.GetExportFieldsAsync(db));});
  app.MapPost("/api/batch-query",async(HttpRequest r,ResourceDb db,ILogger<ApiHost> logger)=>{var actor=Auth(r);return actor is null?Results.Unauthorized():await BatchQueryOperations.ProcessAsync(r,db,actor.Value.Id,logger);}).DisableAntiforgery();
  app.MapGet("/api/batch-query",async(HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();return Results.Ok(await db.BatchTasks.Where(x=>x.UserId==a.Value.Id||a.Value.Role=="Admin").OrderByDescending(x=>x.CreatedAtUtc).Take(100).Select(x=>DtoMapper.Task(x)).ToListAsync());});
  app.MapGet("/api/batch-query/{id:long}",async(long id,HttpRequest r,ResourceDb db)=>{var a=Auth(r);if(a is null)return Results.Unauthorized();var t=await db.BatchTasks.Include(x=>x.Results).FirstOrDefaultAsync(x=>x.Id==id&&(x.UserId==a.Value.Id||a.Value.Role=="Admin"));if(t is null)return Results.NotFound();return Results.Ok(new BatchTaskDetailDto(DtoMapper.Task(t),BatchQueryOperations.ToResultDtos(t)));});
  app.MapGet("/api/batch-query/{id:long}/export",async(long id,HttpRequest r,ResourceDb db,ServerConfig c)=>{var a=Auth(r);return a is null?Results.Unauthorized():await BatchQueryOperations.ExportAsync(id,r,db,c,a.Value.Id,a.Value.Role=="Admin");});
  app.MapPost("/api/products/import",async(HttpRequest r,ResourceDb db,ServerConfig config,ILogger<ApiHost> logger)=>
  {
   try{return await ImportProductsAsync(r,db,config);}
   catch(Exception ex)
   {
    var cause=ex.GetBaseException();logger.LogError(ex,"产品导入时发生未处理异常");
    return Results.Text($"服务器处理导入时发生异常：{cause.GetType().Name}：{cause.Message}","text/plain; charset=utf-8",statusCode:500);
   }
  }).DisableAntiforgery();
  try { await app.StartAsync(); _app=app; }
  catch { await app.DisposeAsync(); throw; }
 }
 public async Task StopAsync(){if(_app is not null){await _app.StopAsync();await _app.DisposeAsync();_app=null;}}
 // 图片文件名包含产品编码、UTC 上传时间和随机标识，避免不同产品覆盖文件。
 private static void MapDevelopmentEndpoints(WebApplication app)
 {
  app.MapGet("/api/development/stage-owners",async(HttpRequest request,ResourceDb db)=>Auth(request)is null?Results.Unauthorized():Results.Ok(await db.Users.AsNoTracking().Where(user=>user.IsActive).OrderBy(user=>user.DisplayName).Select(user=>new DevelopmentStageOwnerDto(user.DisplayName)).Distinct().ToArrayAsync()));
  app.MapGet("/api/development/sku-label",async(HttpRequest request,ResourceDb db)=>{if(Auth(request)is null)return Results.Unauthorized();var setting=await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(item=>item.Key=="DevelopmentSkuLabel");return Results.Ok(new DevelopmentSkuLabelDto(string.IsNullOrWhiteSpace(setting?.Value)?"SKU":setting.Value));});
  app.MapPut("/api/development/sku-label",async(DevelopmentSkuLabelDto request,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var label=request.Label?.Trim();if(string.IsNullOrWhiteSpace(label)||label.Length>100)return Results.BadRequest("SKU 显示名称必须为 1 到 100 个字符");var setting=await db.ApplicationSettings.FirstOrDefaultAsync(item=>item.Key=="DevelopmentSkuLabel");if(setting is null){setting=new ApplicationSettingEntity{Key="DevelopmentSkuLabel"};db.ApplicationSettings.Add(setting);}setting.Value=label;await db.SaveChangesAsync();return Results.Ok(new DevelopmentSkuLabelDto(label));});
   app.MapGet("/api/development/records",async(HttpRequest request,ResourceDb db)=>
  {
   if(Auth(request)is null)return Results.Unauthorized();
   var queryText=request.Query["q"].ToString().Trim();var includeInactive=bool.TryParse(request.Query["includeInactive"],out var inactive)&&inactive;
   var page=int.TryParse(request.Query["page"],out var p)?Math.Max(1,p):1;var size=int.TryParse(request.Query["pageSize"],out var s)?s==0?0:new[]{20,50,100,200}.Contains(s)?s:20:20;
   var query=db.DevelopmentRecords.AsNoTracking().Where(record=>includeInactive||record.IsActive).Include(record=>record.Images).Include(record=>record.FieldValues).ThenInclude(value=>value.Field).AsQueryable();
   if(queryText.Length>0){var pattern="%"+queryText+"%";query=query.Where(record=>EF.Functions.Like(record.Sku,pattern)||record.FieldValues.Any(value=>value.Field.IsActive&&EF.Functions.Like(value.Value,pattern)));}
   var total=await query.CountAsync();var ordered=query.OrderBy(record=>record.Sku).ThenBy(record=>record.Id);var items=size==0?await ordered.ToListAsync():await ordered.Skip((page-1)*size).Take(size).ToListAsync();
    var mapped=new List<DevelopmentRecordDto>();foreach(var item in items)mapped.Add(await ToDevelopmentRecordDtoAsync(db,item));return Results.Ok(new DevelopmentRecordPageDto(total,page,size,mapped));
  });
   app.MapGet("/api/development/records/{id:long}",async(long id,HttpRequest request,ResourceDb db)=>{if(Auth(request)is null)return Results.Unauthorized();var record=await DevelopmentRecordQuery(db).FirstOrDefaultAsync(value=>value.Id==id);return record is null?Results.NotFound():Results.Ok(await ToDevelopmentRecordDtoAsync(db,record));});
  app.MapPost("/api/development/records",async(DevelopmentRecordSaveRequest request,HttpRequest http,ResourceDb db)=>
  {
   var actor=Auth(http);if(actor is null)return Results.Unauthorized();var sku=request.Sku?.Trim()??"";if(sku.Length>64)return Results.BadRequest("SKU 不能超过 64 个字符");
   var values=await ResolveDevelopmentValuesAsync(db,request.FieldValuesById);var error=await ValidateDevelopmentValuesAsync(db,values);if(error is not null)return Results.BadRequest(error);
   var now=DateTime.UtcNow;var record=new DevelopmentRecordEntity{Sku=sku,IsActive=request.IsActive,CreatedAtUtc=now,UpdatedAtUtc=now,CreatedByUsername=actor.Value.Name,UpdatedByUsername=actor.Value.Name};db.DevelopmentRecords.Add(record);
    try{await using var transaction=await db.Database.BeginTransactionAsync();await db.SaveChangesAsync();await SaveDevelopmentValuesAsync(db,record,values);if(request.MilestoneFieldIds is not null)await BindMilestoneTemplatesAsync(db,record.Id,request.MilestoneFieldIds);await db.SaveChangesAsync();await transaction.CommitAsync();}
    catch(InvalidOperationException ex){return Results.BadRequest(ex.Message);}catch(DbUpdateException){return Results.Conflict("该开发档案 SKU 已存在或字段值无效");}
    return Results.Created($"/api/development/records/{record.Id}",await ToDevelopmentRecordDtoAsync(db,await DevelopmentRecordQuery(db).FirstAsync(value=>value.Id==record.Id)));
  });
  app.MapPut("/api/development/records/{id:long}",async(long id,DevelopmentRecordSaveRequest request,HttpRequest http,ResourceDb db)=>
  {
   var actor=Auth(http);if(actor is null)return Results.Unauthorized();var record=await db.DevelopmentRecords.Include(value=>value.FieldValues).FirstOrDefaultAsync(value=>value.Id==id);if(record is null)return Results.NotFound();
   var sku=request.Sku?.Trim()??"";if(sku.Length>64)return Results.BadRequest("SKU 不能超过 64 个字符");var values=await ResolveDevelopmentValuesAsync(db,request.FieldValuesById);var error=await ValidateDevelopmentValuesAsync(db,values);if(error is not null)return Results.BadRequest(error);
   record.Sku=sku;record.IsActive=request.IsActive;record.UpdatedAtUtc=DateTime.UtcNow;record.UpdatedByUsername=actor.Value.Name;db.DevelopmentFieldValues.RemoveRange(record.FieldValues);record.FieldValues.Clear();
    try{await using var transaction=await db.Database.BeginTransactionAsync();await db.SaveChangesAsync();await SaveDevelopmentValuesAsync(db,record,values);if(request.MilestoneFieldIds is not null)await BindMilestoneTemplatesAsync(db,record.Id,request.MilestoneFieldIds);await db.SaveChangesAsync();await transaction.CommitAsync();}
   catch(InvalidOperationException ex){return Results.BadRequest(ex.Message);}catch(DbUpdateException){return Results.Conflict("该开发档案 SKU 已存在或字段值无效");}
    return Results.Ok(await ToDevelopmentRecordDtoAsync(db,await DevelopmentRecordQuery(db).FirstAsync(value=>value.Id==id)));
  });
  app.MapDelete("/api/development/records/{id:long}",async(long id,HttpRequest request,ResourceDb db,ServerConfig config)=>
  {
   if(Auth(request)is null)return Results.Unauthorized();var record=await db.DevelopmentRecords.Include(value=>value.Images).Include(value=>value.FieldValues).FirstOrDefaultAsync(value=>value.Id==id);if(record is null)return Results.NotFound();var warnings=new List<string>();
   foreach(var image in record.Images.Where(image=>image.SourceType=="Nas")){var path=ResolveNasPath(config.NasPath,image.Location);if(path is not null&&File.Exists(path))try{File.Delete(path);}catch(Exception ex){warnings.Add($"{image.OriginalName??image.Location}：{ex.Message}");}}
    var milestoneProgress=await db.DevelopmentMilestoneProgress.Where(progress=>progress.RecordId==id).ToListAsync();var milestoneBindings=await db.DevelopmentMilestoneBindings.Where(binding=>binding.RecordId==id).ToListAsync();db.DevelopmentMilestoneProgress.RemoveRange(milestoneProgress);db.DevelopmentMilestoneBindings.RemoveRange(milestoneBindings);db.DevelopmentFieldValues.RemoveRange(record.FieldValues);db.DevelopmentImages.RemoveRange(record.Images);db.DevelopmentRecords.Remove(record);await db.SaveChangesAsync();return Results.Ok(new{Deleted=true,CleanupWarnings=warnings.ToArray()});
  });
   app.MapGet("/api/development/fields",async(HttpRequest request,ResourceDb db)=>{if(Auth(request)is null)return Results.Unauthorized();var fields=await db.DevelopmentFields.Include(field=>field.Options).Include(field=>field.MilestoneStages).OrderBy(field=>field.Id).ToListAsync();return Results.Ok(fields.Select(ToDevelopmentFieldDto).ToArray());});
   app.MapPost("/api/development/fields",async(CreateProductFieldRequest request,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var name=request.Name.Trim();if(name.Length==0||request.Type is not("Text" or "Select" or "Milestone"))return Results.BadRequest("字段名称或类型无效");var field=new DevelopmentFieldEntity{Name=name,Type=request.Type,GroupName=request.Type=="Milestone"?"开发阶段":""};db.DevelopmentFields.Add(field);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("开发字段名称已存在");}return Results.Ok(ToDevelopmentFieldDto(field));});
   app.MapPut("/api/development/fields/{id:long}",async(long id,UpdateProductFieldRequest request,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var field=await db.DevelopmentFields.FindAsync(id);if(field is null)return Results.NotFound();var name=request.Name.Trim();if(name.Length==0)return Results.BadRequest("字段名称不能为空");field.Name=name;field.IsActive=request.IsActive;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("开发字段名称已存在");}return Results.Ok();});
   app.MapGet("/api/development/fields/{id:long}/milestone-stages",async(long id,HttpRequest request,ResourceDb db)=>{if(Auth(request)is null)return Results.Unauthorized();var field=await db.DevelopmentFields.FindAsync(id);if(field is null||field.Type!="Milestone")return Results.NotFound();var stages=await db.DevelopmentMilestoneStages.Where(stage=>stage.FieldId==id).OrderBy(stage=>stage.SortOrder).ThenBy(stage=>stage.Id).Select(stage=>new DevelopmentMilestoneStageTemplateDto(stage.Id,stage.Name,stage.SortOrder,stage.IsActive)).ToArrayAsync();return Results.Ok(stages);});
   app.MapPost("/api/development/fields/{id:long}/milestone-stages",async(long id,CreateDevelopmentMilestoneStageRequest request,HttpRequest http,ResourceDb db)=>
   {
    if(Auth(http)is null)return Results.Unauthorized();var field=await db.DevelopmentFields.FindAsync(id);var name=request.Name.Trim();if(field is null||field.Type!="Milestone"||name.Length==0||name.Length>200)return Results.BadRequest("里程碑字段或阶段名称无效");var stage=new DevelopmentMilestoneStageEntity{FieldId=id,Name=name,SortOrder=request.SortOrder};db.DevelopmentMilestoneStages.Add(stage);
    try
    {
     await using var transaction=await db.Database.BeginTransactionAsync();await db.SaveChangesAsync();
     // 新模板阶段立即补入所有已绑定档案，保留每个档案现有的独立进度。
     var bindings=await db.DevelopmentMilestoneBindings.AsNoTracking().Where(binding=>binding.FieldId==id).Select(binding=>new{binding.RecordId,binding.IsHidden}).ToArrayAsync();var recordIds=bindings.Select(binding=>binding.RecordId).ToArray();var existing=recordIds.Length==0?new HashSet<long>():await db.DevelopmentMilestoneProgress.Where(progress=>progress.StageTemplateId==stage.Id&&recordIds.Contains(progress.RecordId)).Select(progress=>progress.RecordId).ToHashSetAsync();
     var newProgress=bindings.Where(binding=>!existing.Contains(binding.RecordId)).Select(binding=>new DevelopmentMilestoneStageProgressEntity{RecordId=binding.RecordId,StageTemplateId=stage.Id,StageName=stage.Name,SortOrder=stage.SortOrder,IsHidden=binding.IsHidden}).ToArray();
     if(newProgress.Length>0){db.DevelopmentMilestoneProgress.AddRange(newProgress);using(OperationAuditScope.Suppress())await db.SaveChangesAsync();}
     await transaction.CommitAsync();
    }
    catch(DbUpdateException){return Results.Conflict("该阶段名称已存在");}
    return Results.Ok(new DevelopmentMilestoneStageTemplateDto(stage.Id,stage.Name,stage.SortOrder));
   });
   app.MapPut("/api/development/fields/{id:long}/milestone-stages/{stageId:long}",async(long id,long stageId,UpdateDevelopmentMilestoneStageRequest request,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var stage=await db.DevelopmentMilestoneStages.FirstOrDefaultAsync(item=>item.Id==stageId&&item.FieldId==id);if(stage is null)return Results.NotFound();var name=request.Name.Trim();if(name.Length==0||name.Length>200)return Results.BadRequest("阶段名称无效");stage.Name=name;stage.SortOrder=request.SortOrder;stage.IsActive=request.IsActive;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("该阶段名称已存在");}return Results.Ok();});
   app.MapDelete("/api/development/fields/{id:long}/milestone-stages/{stageId:long}",async(long id,long stageId,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var used=await db.DevelopmentMilestoneProgress.AnyAsync(progress=>progress.StageTemplateId==stageId);if(used)return Results.Conflict("阶段已被开发档案使用，请停用而不要删除");var stage=await db.DevelopmentMilestoneStages.FirstOrDefaultAsync(item=>item.Id==stageId&&item.FieldId==id);if(stage is null)return Results.NotFound();db.DevelopmentMilestoneStages.Remove(stage);await db.SaveChangesAsync();return Results.NoContent();});
   app.MapDelete("/api/development/fields/{id:long}",async(long id,HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();var field=await db.DevelopmentFields.Include(value=>value.Options).FirstOrDefaultAsync(value=>value.Id==id);if(field is null)return Results.NotFound();var isUsed=await db.DevelopmentFieldValues.AnyAsync(value=>value.FieldId==id)||(field.Type=="Milestone"&&(await db.DevelopmentMilestoneProgress.AnyAsync(progress=>progress.StageTemplate.FieldId==id)||await db.DevelopmentMilestoneBindings.AnyAsync(binding=>binding.FieldId==id)));var isAdmin=await IsAdministratorAsync(http,db);if(!isAdmin&&(!await HasPermissionAsync(http,db,"developmentCategoryArchive.delete")||isUsed&&!await HasPermissionAsync(http,db,"developmentCategoryArchive.deleteUsedFields")))return Results.StatusCode(403);await using var transaction=await db.Database.BeginTransactionAsync();try{var progress=await db.DevelopmentMilestoneProgress.Where(value=>value.StageTemplate.FieldId==id).ToListAsync();var bindings=await db.DevelopmentMilestoneBindings.Where(value=>value.FieldId==id).ToListAsync();var values=await db.DevelopmentFieldValues.Where(value=>value.FieldId==id).ToListAsync();var stages=await db.DevelopmentMilestoneStages.Where(value=>value.FieldId==id).ToListAsync();db.DevelopmentMilestoneProgress.RemoveRange(progress);db.DevelopmentMilestoneBindings.RemoveRange(bindings);db.DevelopmentFieldValues.RemoveRange(values);db.DevelopmentFieldOptions.RemoveRange(field.Options);db.DevelopmentMilestoneStages.RemoveRange(stages);db.DevelopmentFields.Remove(field);await db.SaveChangesAsync();await transaction.CommitAsync();return Results.NoContent();}catch(Exception ex){await transaction.RollbackAsync();return Results.Problem("字段及关联阶段数据删除失败，事务已回滚："+ex.Message);}});
  app.MapPost("/api/development/fields/{id:long}/options",async(long id,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var body=await http.ReadFromJsonAsync<Dictionary<string,string>>();var name=body?.GetValueOrDefault("name")?.Trim();var field=await db.DevelopmentFields.FindAsync(id);if(field is null||field.Type!="Select"||string.IsNullOrWhiteSpace(name))return Results.BadRequest("下拉字段或选项名称无效");var option=new DevelopmentFieldOptionEntity{FieldId=id,Name=name};db.DevelopmentFieldOptions.Add(option);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("选项已存在");}return Results.Ok(new DictionaryItemDto(option.Id,option.Name,true));});
  app.MapPut("/api/development/fields/{id:long}/options/{optionId:long}",async(long id,long optionId,UpdateProductFieldOptionRequest request,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var option=await db.DevelopmentFieldOptions.FirstOrDefaultAsync(value=>value.Id==optionId&&value.FieldId==id);if(option is null)return Results.NotFound();var name=request.Name.Trim();if(name.Length==0)return Results.BadRequest("选项名称不能为空");if(await db.DevelopmentFieldValues.AnyAsync(value=>value.FieldId==id&&value.Value==option.Name)&&name!=option.Name)return Results.Conflict("该选项正在被开发档案使用，不能改名");option.Name=name;option.IsActive=request.IsActive;try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict("选项名称已存在");}return Results.Ok();});
  app.MapDelete("/api/development/fields/{id:long}/options/{optionId:long}",async(long id,long optionId,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var option=await db.DevelopmentFieldOptions.FirstOrDefaultAsync(value=>value.Id==optionId&&value.FieldId==id);if(option is null)return Results.NotFound();if(await db.DevelopmentFieldValues.AnyAsync(value=>value.FieldId==id&&value.Value==option.Name))return Results.Conflict("该选项正在被开发档案使用，不能删除");db.DevelopmentFieldOptions.Remove(option);await db.SaveChangesAsync();return Results.NoContent();});
   app.MapPost("/api/development/records/{id:long}/milestones/{fieldId:long}/bind",async(long id,long fieldId,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();if(!await db.DevelopmentRecords.AnyAsync(record=>record.Id==id))return Results.NotFound();try{await BindMilestoneTemplatesAsync(db,id,[fieldId]);await db.SaveChangesAsync();}catch(InvalidOperationException ex){return Results.BadRequest(ex.Message);}return Results.Ok(await DevelopmentMilestonesForRecordAsync(db,id));});
   app.MapDelete("/api/development/records/{id:long}/milestones/{fieldId:long}/bind",async(long id,long fieldId,HttpRequest http,ResourceDb db)=>{if(Auth(http)is null)return Results.Unauthorized();var binding=await db.DevelopmentMilestoneBindings.FirstOrDefaultAsync(item=>item.RecordId==id&&item.FieldId==fieldId);if(binding is null)return Results.NoContent();binding.IsHidden=true;var current=await db.DevelopmentMilestoneProgress.Where(progress=>progress.RecordId==id&&progress.StageTemplate.FieldId==fieldId).ToListAsync();foreach(var item in current)item.IsHidden=true;await db.SaveChangesAsync();return Results.NoContent();});
   app.MapPut("/api/development/records/{id:long}/milestones/{fieldId:long}/stages/{progressId:long}",async(long id,long fieldId,long progressId,UpdateDevelopmentMilestoneStageProgressRequest request,HttpRequest http,ResourceDb db)=>{var actor=Auth(http);if(actor is null)return Results.Unauthorized();if(request.StartDate.HasValue&&request.DueDate.HasValue&&request.DueDate<request.StartDate)return Results.BadRequest("预计完成日期不能早于开始日期");if(request.Remark?.Length>2000)return Results.BadRequest("阶段备注不能超过 2000 个字符");var progress=await db.DevelopmentMilestoneProgress.Include(item=>item.StageTemplate).FirstOrDefaultAsync(item=>item.Id==progressId&&item.RecordId==id&&item.StageTemplate.FieldId==fieldId);if(progress is null)return Results.NotFound();progress.Owner=string.IsNullOrWhiteSpace(request.Owner)?null:request.Owner.Trim();progress.Remark=string.IsNullOrWhiteSpace(request.Remark)?null:request.Remark.Trim();progress.StartDate=request.StartDate;progress.DueDate=request.DueDate;progress.IsCompleted=request.IsCompleted;progress.IsBlocked=request.IsBlocked&&!request.IsCompleted;progress.CompletedDate=request.IsCompleted?request.CompletedDate??DateOnly.FromDateTime(DateTime.Now):null;var record=await db.DevelopmentRecords.FirstAsync(item=>item.Id==id);record.UpdatedAtUtc=DateTime.UtcNow;record.UpdatedByUsername=actor.Value.Name;await db.SaveChangesAsync();return Results.Ok((await DevelopmentMilestonesForRecordAsync(db,id)).FirstOrDefault(item=>item.FieldId==fieldId));});
  app.MapPost("/api/development/records/{id:long}/images",UploadDevelopmentImageAsync).DisableAntiforgery();
  app.MapPost("/api/development/records/{id:long}/image-url",async(long id,HttpRequest request,ResourceDb db)=>{if(Auth(request)is null)return Results.Unauthorized();var body=await request.ReadFromJsonAsync<Dictionary<string,string>>();if(!await db.DevelopmentRecords.AnyAsync(record=>record.Id==id)||!Uri.TryCreate(body?.GetValueOrDefault("url"),UriKind.Absolute,out var uri)||uri.Scheme is not("http" or "https"))return Results.BadRequest("开发档案或图片 URL 无效");var image=new DevelopmentImageEntity{RecordId=id,SourceType="Url",Location=uri.ToString(),OriginalName=uri.Host,IsPrimary=!await db.DevelopmentImages.AnyAsync(value=>value.RecordId==id)};db.DevelopmentImages.Add(image);await db.SaveChangesAsync();return Results.Ok(image.Id);});
  app.MapDelete("/api/development/records/{recordId:long}/images/{imageId:long}",DeleteDevelopmentImageAsync);
  app.MapGet("/api/development/images/{id:long}",async(long id,HttpRequest request,ResourceDb db,ServerConfig config)=>{if(Auth(request)is null)return Results.Unauthorized();var image=await db.DevelopmentImages.FindAsync(id);if(image is null)return Results.NotFound();if(image.SourceType=="Url")return Results.Redirect(image.Location);var path=ResolveNasPath(config.NasPath,image.Location);if(path is null||!File.Exists(path))return Results.NotFound("图片文件不存在或 NAS 不可用");return Results.File(path,image.ContentType??"application/octet-stream");});
 }

 private static IQueryable<DevelopmentRecordEntity> DevelopmentRecordQuery(ResourceDb db)=>db.DevelopmentRecords.AsNoTracking().Include(record=>record.Images).Include(record=>record.FieldValues).ThenInclude(value=>value.Field);
  private static async Task<DevelopmentRecordDto> ToDevelopmentRecordDtoAsync(ResourceDb db,DevelopmentRecordEntity record){var milestones=await DevelopmentMilestonesForRecordAsync(db,record.Id);var selected=await db.DevelopmentMilestoneBindings.Where(binding=>binding.RecordId==record.Id&&!binding.IsHidden&&binding.Field.IsActive).Select(binding=>binding.FieldId).ToArrayAsync();var overall=MilestoneProgressCalculator.Aggregate(milestones.SelectMany(milestone=>milestone.Stages).Select(stage=>stage.ProgressPercent));return new(record.Id,record.Sku,record.IsActive,record.Images.OrderByDescending(image=>image.IsPrimary).ThenBy(image=>image.SortOrder).Select(image=>new ProductImageDto(image.Id,"Development",image.Location,image.OriginalName,image.IsPrimary,image.SortOrder)).ToArray(),record.CreatedAtUtc,record.UpdatedAtUtc,record.CreatedByUsername,record.UpdatedByUsername,record.FieldValues.Where(value=>value.Field.IsActive).ToDictionary(value=>value.FieldId.ToString(),value=>value.Value),milestones,selected,overall);}
  private static ProductFieldDto ToDevelopmentFieldDto(DevelopmentFieldEntity field)=>new(field.Id,field.Name,field.Type,field.IsActive,field.Options.OrderBy(option=>option.Id).Select(option=>new DictionaryItemDto(option.Id,option.Name,option.IsActive)).ToArray(),null,field.GroupName);
  private static async Task<DevelopmentMilestoneDto[]> DevelopmentMilestonesForRecordAsync(ResourceDb db,long recordId)
  {
   var bindings=await db.DevelopmentMilestoneBindings.AsNoTracking().Where(binding=>binding.RecordId==recordId&&!binding.IsHidden&&binding.Field.IsActive).Select(binding=>new{binding.FieldId,FieldName=binding.Field.Name}).ToArrayAsync();
   var items=await db.DevelopmentMilestoneProgress.AsNoTracking().Where(progress=>progress.RecordId==recordId&&!progress.IsHidden&&progress.StageTemplate.Field.IsActive).Select(progress=>new{progress.Id,FieldId=progress.StageTemplate.FieldId,FieldName=progress.StageTemplate.Field.Name,progress.StageName,progress.SortOrder,progress.Owner,progress.Remark,progress.StartDate,progress.DueDate,progress.CompletedDate,progress.IsCompleted,progress.IsBlocked}).ToArrayAsync();
   var today=DateOnly.FromDateTime(DateTime.Now);
   var grouped=items.GroupBy(item=>new{item.FieldId,item.FieldName}).ToDictionary(group=>group.Key.FieldId,group=>
   {
    var stages=group.OrderBy(item=>item.SortOrder).ThenBy(item=>item.Id).Select(item=>{var calculated=MilestoneProgressCalculator.Calculate(item.StartDate,item.DueDate,item.CompletedDate,item.IsCompleted,item.IsBlocked,today);return new DevelopmentMilestoneStageDto(item.Id,item.FieldId,item.StageName,item.SortOrder,item.Owner,item.StartDate,item.DueDate,item.CompletedDate,item.IsCompleted,item.IsBlocked,calculated.Percent,calculated.Status,item.Remark);}).ToArray();
    var overall=MilestoneProgressCalculator.Aggregate(stages.Select(stage=>stage.ProgressPercent));
    return new DevelopmentMilestoneDto(group.Key.FieldId,group.Key.FieldId,group.Key.FieldName,stages,overall,stages.Count(stage=>stage.IsCompleted));
   });
   return bindings.Select(binding=>grouped.GetValueOrDefault(binding.FieldId)??new DevelopmentMilestoneDto(binding.FieldId,binding.FieldId,binding.FieldName,[],null,0)).ToArray();
  }
  private static async Task BindMilestoneTemplatesAsync(ResourceDb db,long recordId,IReadOnlyList<long> fieldIds){var selected=fieldIds.Distinct().ToHashSet();var fields=await db.DevelopmentFields.Include(field=>field.MilestoneStages).Where(field=>fieldIds.Contains(field.Id)&&field.Type=="Milestone"&&field.IsActive).ToListAsync();if(fields.Select(field=>field.Id).Distinct().Count()!=selected.Count)throw new InvalidOperationException("里程碑字段无效或已停用");var bindings=await db.DevelopmentMilestoneBindings.Where(binding=>binding.RecordId==recordId).ToListAsync();foreach(var binding in bindings)binding.IsHidden=!selected.Contains(binding.FieldId);var existingFieldIds=bindings.Select(binding=>binding.FieldId).ToHashSet();var existingProgress=await db.DevelopmentMilestoneProgress.Where(progress=>progress.RecordId==recordId).ToListAsync();foreach(var field in fields){if(existingFieldIds.Contains(field.Id)){bindings.First(binding=>binding.FieldId==field.Id).IsHidden=false;foreach(var progress in existingProgress.Where(progress=>progress.StageTemplate.FieldId==field.Id))progress.IsHidden=false;continue;}db.DevelopmentMilestoneBindings.Add(new DevelopmentRecordMilestoneBindingEntity{RecordId=recordId,FieldId=field.Id});foreach(var stage in field.MilestoneStages.Where(stage=>stage.IsActive).OrderBy(stage=>stage.SortOrder).ThenBy(stage=>stage.Id))db.DevelopmentMilestoneProgress.Add(new DevelopmentMilestoneStageProgressEntity{RecordId=recordId,StageTemplateId=stage.Id,StageName=stage.Name,SortOrder=stage.SortOrder});}}
 private static Task<Dictionary<long,string>> ResolveDevelopmentValuesAsync(ResourceDb db,IReadOnlyDictionary<string,string>? request){var values=new Dictionary<long,string>();foreach(var pair in request??new Dictionary<string,string>())if(long.TryParse(pair.Key,out var id))values[id]=pair.Value?.Trim()??"";return Task.FromResult(values);}
 private static async Task<string?> ValidateDevelopmentValuesAsync(ResourceDb db,IReadOnlyDictionary<long,string> values){var fields=await db.DevelopmentFields.Include(field=>field.Options).Where(field=>field.IsActive).ToDictionaryAsync(field=>field.Id);if(values.Keys.Except(fields.Keys).Any())return "字段包含无效或已停用项";foreach(var pair in values){if(pair.Value.Length>2000)return "字段值不能超过 2000 个字符";var field=fields[pair.Key];if(field.Type=="Select"&&pair.Value.Length>0&&!field.Options.Any(option=>option.IsActive&&option.Name==pair.Value))return $"字段“{field.Name}”必须选择有效选项";}return null;}
 private static Task SaveDevelopmentValuesAsync(ResourceDb db,DevelopmentRecordEntity record,IReadOnlyDictionary<long,string> values){foreach(var pair in values.Where(pair=>pair.Value.Length>0))record.FieldValues.Add(new DevelopmentFieldValueEntity{Record=record,FieldId=pair.Key,Value=pair.Value});return Task.CompletedTask;}
 private static IResult? ValidateImageUpload(IFormFile? file){if(file is null||file.Length==0)return Results.BadRequest("缺少图片文件");var extension=Path.GetExtension(file.FileName).ToLowerInvariant();return extension is ".jpg" or ".jpeg" or ".png" or ".webp"?null:Results.BadRequest("只支持 JPG、PNG、WEBP");}
 private static string? ResolveNasPath(string rootPath,string relativePath){var root=Path.GetFullPath(rootPath);var path=Path.GetFullPath(Path.Combine(root,relativePath));return path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?path:null;}
 private static async Task<IResult> UploadDevelopmentImageAsync(long id,HttpRequest request,ResourceDb db,ServerConfig config){if(Auth(request)is null)return Results.Unauthorized();var record=await db.DevelopmentRecords.FindAsync(id);if(record is null)return Results.NotFound();var file=request.Form.Files.FirstOrDefault();var invalid=ValidateImageUpload(file);if(invalid is not null)return invalid;var now=DateTime.UtcNow;var extension=Path.GetExtension(file!.FileName).ToLowerInvariant();var stem=string.IsNullOrWhiteSpace(record.Sku)?"NO-SKU":System.Text.RegularExpressions.Regex.Replace(record.Sku,@"[^A-Za-z0-9_-]","_");var directory=Path.Combine(config.NasPath,now.ToString("yyyy"),now.ToString("MM"));Directory.CreateDirectory(directory);var name=$"{stem}_{now:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}{extension}";var path=Path.Combine(directory,name);await using(var stream=File.Create(path))await file.CopyToAsync(stream);var image=new DevelopmentImageEntity{RecordId=id,Location=Path.GetRelativePath(config.NasPath,path),OriginalName=Path.GetFileName(file.FileName),ContentType=file.ContentType,FileSize=file.Length,IsPrimary=!await db.DevelopmentImages.AnyAsync(value=>value.RecordId==id)};db.DevelopmentImages.Add(image);await db.SaveChangesAsync();return Results.Ok(new ProductImageDto(image.Id,"Development",image.Location,image.OriginalName,image.IsPrimary,image.SortOrder));}
 private static async Task<IResult> DeleteDevelopmentImageAsync(long recordId,long imageId,HttpRequest request,ResourceDb db,ServerConfig config){if(Auth(request)is null)return Results.Unauthorized();var image=await db.DevelopmentImages.FirstOrDefaultAsync(value=>value.Id==imageId&&value.RecordId==recordId);if(image is null)return Results.NotFound();db.DevelopmentImages.Remove(image);await db.SaveChangesAsync();var warnings=new List<string>();if(image.SourceType=="Nas"){var path=ResolveNasPath(config.NasPath,image.Location);if(path is not null&&File.Exists(path))try{File.Delete(path);}catch(Exception ex){warnings.Add(ex.Message);}}return Results.Ok(new{Deleted=true,CleanupWarnings=warnings.ToArray()});}

 private static async Task<IResult> UploadProductImageBySkuAsync(long id,HttpRequest request,ResourceDb db,ServerConfig config)
 {
  var actor=Auth(request);if(actor is null)return Results.Unauthorized();
  if(!await HasPermissionAsync(request,db,"productArchive.create")&&!await HasPermissionAsync(request,db,"productArchive.edit"))return Results.StatusCode(403);
  var product=await db.Products.FirstOrDefaultAsync(x=>x.Id==id);if(product is null)return Results.NotFound();
  var file=request.Form.Files.FirstOrDefault();if(file is null||file.Length==0)return Results.BadRequest("缺少图片文件");
  var extension=Path.GetExtension(file.FileName).ToLowerInvariant();if(extension is not(".jpg" or ".jpeg" or ".png" or ".webp"))return Results.BadRequest("只支持 JPG、PNG、WEBP");
  var root=Path.GetFullPath(config.NasPath);var directory=Path.Combine(root,DateTime.UtcNow.ToString("yyyy"),DateTime.UtcNow.ToString("MM"));Directory.CreateDirectory(directory);
  var safeSku=System.Text.RegularExpressions.Regex.Replace(product.Sku,@"[^A-Za-z0-9_-]","_");var uploadedAt=DateTime.UtcNow;var fileName=$"{safeSku}_{uploadedAt:yyyyMMddTHHmmssfffZ}_{Guid.NewGuid():N}{extension}";var fullPath=Path.Combine(directory,fileName);
  try{await using var stream=File.Create(fullPath);await file.CopyToAsync(stream);}catch(Exception ex){return Results.Problem($"图片写入 NAS 失败：{ex.Message}",statusCode:503);}
  var image=new ProductImageEntity{ProductId=id,Product=product,SourceType="Nas",Location=Path.GetRelativePath(root,fullPath),OriginalName=Path.GetFileName(file.FileName),ContentType=file.ContentType,FileSize=file.Length,IsPrimary=!await db.Images.AnyAsync(x=>x.ProductId==id),CreatedAtUtc=uploadedAt};
  db.Images.Add(image);try{await db.SaveChangesAsync();}catch{try{File.Delete(fullPath);}catch{}throw;}
  return Results.Ok(new ProductImageDto(image.Id,image.SourceType,image.Location,image.OriginalName,image.IsPrimary,image.SortOrder));
 }
 // 先将 NAS 图片移入同一共享盘的暂存目录，数据库操作失败时可以恢复原文件。
 private static async Task<IResult> DeleteProductAsync(long id,HttpRequest request,ResourceDb db,ServerConfig config)
 {
  var actor=Auth(request);if(actor is null)return Results.Unauthorized();
  if(!await HasPermissionAsync(request,db,"productArchive.delete"))return Results.StatusCode(403);
  var product=await db.Products.Include(x=>x.Oes).Include(x=>x.CustomerNumbers).Include(x=>x.Images).Include(x=>x.FieldValues).FirstOrDefaultAsync(x=>x.Id==id);
  if(product is null)return Results.NotFound();
  var nasImages=product.Images.Where(x=>x.SourceType.Equals("Nas",StringComparison.OrdinalIgnoreCase)).ToArray();
  var root=Path.GetFullPath(config.NasPath);
  if(nasImages.Length>0&&!Directory.Exists(root))return Results.Problem("NAS 图片目录不可用，产品未删除。",statusCode:503);
  var rootPrefix=root.EndsWith(Path.DirectorySeparatorChar)?root:root+Path.DirectorySeparatorChar;
  var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var image in nasImages)
  {
   var path=Path.GetFullPath(Path.Combine(root,image.Location));
   if(!path.StartsWith(rootPrefix,StringComparison.OrdinalIgnoreCase))return Results.BadRequest("图片路径超出 NAS 根目录，已取消删除");
   paths.Add(path);
  }
  var stagingDirectory=Path.Combine(root,".product-delete-pending");
  var staged=new List<(string Original,string Temporary)>();
  try
  {
   foreach(var path in paths)
   {
    if(!File.Exists(path))continue;
    Directory.CreateDirectory(stagingDirectory);
    var temporary=Path.Combine(stagingDirectory,Guid.NewGuid().ToString("N"));
    File.Move(path,temporary);
    staged.Add((path,temporary));
   }
  }
  catch(Exception ex)
  {
   RestoreStagedImages(staged);
   return Results.Problem($"无法暂存 NAS 图片，产品未删除：{ex.Message}");
  }
  Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction;
  try{transaction=await db.Database.BeginTransactionAsync();}
  catch(Exception ex){RestoreStagedImages(staged);return Results.Problem($"无法启动数据库事务，产品未删除：{ex.Message}");}
  await using(transaction)
  try
  {
    var oeIds=product.Oes.Select(x=>x.OeId).Distinct().ToArray();var customerIds=product.CustomerNumbers.Select(x=>x.CustomerNumberId).Distinct().ToArray();
   db.ProductOes.RemoveRange(product.Oes);
    db.ProductCustomerNumbers.RemoveRange(product.CustomerNumbers);
   db.ProductFieldValues.RemoveRange(product.FieldValues);
   db.Images.RemoveRange(product.Images);
   db.Products.Remove(product);
   await db.SaveChangesAsync();
   var unusedOes=await db.Oes.Where(x=>oeIds.Contains(x.Id)&&!x.Products.Any()).ToListAsync();
   db.Oes.RemoveRange(unusedOes);
    var unusedCustomerNumbers=await db.CustomerNumbers.Where(x=>customerIds.Contains(x.Id)&&!x.Products.Any()).ToListAsync();
    db.CustomerNumbers.RemoveRange(unusedCustomerNumbers);
   await db.SaveChangesAsync();
   await transaction.CommitAsync();
  }
  catch(Exception ex)
  {
   await transaction.RollbackAsync();
   RestoreStagedImages(staged);
   return Results.Problem($"删除数据库记录失败，已尝试恢复 NAS 图片：{ex.Message}");
  }
  var warnings=new List<string>();
  foreach(var file in staged)try{File.Delete(file.Temporary);}catch(Exception ex){warnings.Add($"{Path.GetFileName(file.Original)}：{ex.Message}");}
  try{if(Directory.Exists(stagingDirectory)&&!Directory.EnumerateFileSystemEntries(stagingDirectory).Any())Directory.Delete(stagingDirectory);}catch{}
  return Results.Ok(new{deleted=true,cleanupWarnings=warnings.ToArray()});
 }
 // 暂存文件与元数据删除配合，数据库失败时恢复图片；URL 来源不会删除外部资源。
 private static async Task<IResult> DeleteProductFieldAsync(long id,HttpRequest request,ResourceDb db)
 {
  var actor=Auth(request);if(actor is null)return Results.Unauthorized();
  var user=await db.Users.AsNoTracking().FirstOrDefaultAsync(x=>x.Id==actor.Value.Id&&x.IsActive);
  if(user is null)return Results.Unauthorized();
  var field=await db.ProductFields.FirstOrDefaultAsync(x=>x.Id==id);
  if(field is null)return Results.NotFound();
  var hasValues=await db.ProductFieldValues.AnyAsync(value=>value.FieldId==id)||field.SystemKey switch
  {
   "brand"=>await db.Products.AnyAsync(product=>product.BrandId!=null),
   "name"=>await db.Products.AnyAsync(product=>product.Name!=""),
   "description"=>await db.Products.AnyAsync(product=>product.Description!=null&&product.Description!=""),
   _=>false
  };
  var moduleDelete=await HasPermissionAsync(request,db,"categoryArchive.delete");var deleteUsed=await HasPermissionAsync(request,db,"categoryArchive.deleteUsedFields");
  if(!ProductFieldDeletionPolicy.CanDelete(user.Username,field.SystemKey,hasValues,moduleDelete,deleteUsed))return string.Equals(field.SystemKey,"sku",StringComparison.OrdinalIgnoreCase)?Results.BadRequest("SKU 字段不可删除"):Results.StatusCode(403);
  await using var transaction=await db.Database.BeginTransactionAsync();
  try
  {
   await db.ProductFieldValues.Where(x=>x.FieldId==id).ExecuteDeleteAsync();
   await db.ProductFieldOptions.Where(x=>x.FieldId==id).ExecuteDeleteAsync();
   switch(field.SystemKey)
   {
    case "brand":await db.Products.ExecuteUpdateAsync(update=>update.SetProperty(x=>x.BrandId,(long?)null));break;
    case "description":await db.Products.ExecuteUpdateAsync(update=>update.SetProperty(x=>x.Description,(string?)null));break;
    case "name":await db.Products.ExecuteUpdateAsync(update=>update.SetProperty(x=>x.Name,string.Empty));break;
   }
   {
    var exportSetting=await db.ApplicationSettings.FirstOrDefaultAsync(value=>value.Key=="BatchQueryExportFields");
    if(exportSetting is not null)
    {
     var selected=JsonSerializer.Deserialize<string[]>(exportSetting.Value)??[];
     exportSetting.Value=JsonSerializer.Serialize(selected.Where(key=>key!="field:"+id&&!string.Equals(key,field.SystemKey,StringComparison.OrdinalIgnoreCase)));
    }
    long lastId=0;
    while(true)
    {
     var rows=await db.BatchResults.Where(x=>x.Id>lastId).OrderBy(x=>x.Id).Take(500).ToListAsync();
     if(rows.Count==0)break;
     foreach(var row in rows)row.CandidatesJson=ProductFieldDeletionPolicy.RedactCandidateSnapshots(row.CandidatesJson,field.SystemKey,field.Id);
     lastId=rows[^1].Id;
     await db.SaveChangesAsync();
     // 分批释放历史明细的跟踪，避免大批历史记录长期占用内存。
     foreach(var row in rows)db.Entry(row).State=EntityState.Detached;
    }
   }
   db.ProductFields.Remove(field);
   await db.SaveChangesAsync();
   await transaction.CommitAsync();
   return Results.NoContent();
  }
  catch(Exception ex)
  {
   await transaction.RollbackAsync();
   return Results.Problem("字段及关联数据删除失败，事务已回滚："+ex.Message);
  }
 }

 private static async Task<IResult> DeleteProductImageAsync(long productId,long imageId,HttpRequest request,ResourceDb db,ServerConfig config)
 {
  if(Auth(request)is null)return Results.Unauthorized();
  if(!await HasPermissionAsync(request,db,"productArchive.edit"))return Results.StatusCode(403);
  var image=await db.Images.Include(x=>x.Product).FirstOrDefaultAsync(x=>x.Id==imageId&&x.ProductId==productId);
  if(image is null)return Results.NotFound("图片不存在或已被删除");
  var staged=new List<(string Original,string Temporary)>();
  try
  {
   if(image.SourceType.Equals("Nas",StringComparison.OrdinalIgnoreCase))
   {
    var root=Path.GetFullPath(config.NasPath);var path=Path.GetFullPath(Path.Combine(root,image.Location));
    if(!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return Results.BadRequest("图片路径超出 NAS 根目录");
    if(!Directory.Exists(root))return Results.Problem("NAS 不可用，图片未删除",statusCode:503);
    if(File.Exists(path)){var directory=Path.Combine(root,".product-delete-pending");Directory.CreateDirectory(directory);var temp=Path.Combine(directory,Guid.NewGuid().ToString("N"));File.Move(path,temp);staged.Add((path,temp));}
   }
   db.Images.Remove(image);
   if(image.IsPrimary){var next=await db.Images.Where(x=>x.ProductId==productId&&x.Id!=imageId).OrderBy(x=>x.SortOrder).ThenBy(x=>x.Id).FirstOrDefaultAsync();if(next is not null)next.IsPrimary=true;}
   await db.SaveChangesAsync();
  }
  catch(Exception ex){RestoreStagedImages(staged);return Results.Problem("删除失败，已尝试恢复图片："+ex.Message);}
  var warnings=new List<string>();foreach(var file in staged)try{File.Delete(file.Temporary);}catch(Exception ex){warnings.Add(ex.Message);}
  return Results.Ok(new{deleted=true,cleanupWarnings=warnings});
 }
 private static void RestoreStagedImages(IEnumerable<(string Original,string Temporary)> staged)
 {
  foreach(var file in staged.Reverse())try{Directory.CreateDirectory(Path.GetDirectoryName(file.Original)!);if(File.Exists(file.Temporary))File.Move(file.Temporary,file.Original,true);}catch{}
 }
 private sealed record ImportedSheetImage(int RowNumber,byte[] Bytes,string ContentType,string Extension);

 private static async Task<IResult> ImportProductsAsync(HttpRequest r,ResourceDb db,ServerConfig config)
 {
  var actor=Auth(r);if(actor is null)return Results.Unauthorized();if(!r.HasFormContentType)return Results.BadRequest("请选择 Excel 或 CSV 文件");
  IFormFile file;
  try{var form=await r.ReadFormAsync();if(form.Files.Count==0)return Results.BadRequest("请选择 Excel 或 CSV 文件");file=form.Files[0];}
  catch(Exception ex){return Results.BadRequest($"上传文件请求体读取失败，内容复制中断：{ex.Message}");}
  var extension=Path.GetExtension(file.FileName).ToLowerInvariant();var rows=new List<string[]>();var imageRows=new Dictionary<int,List<ImportedSheetImage>>();var imageWarnings=new List<ImportImageWarningDto>();
  try
  {
   if(extension==".csv"){using var parser=new TextFieldParser(file.OpenReadStream());parser.TextFieldType=FieldType.Delimited;parser.SetDelimiters(",");parser.HasFieldsEnclosedInQuotes=true;while(!parser.EndOfData)rows.Add(parser.ReadFields()??[]);}
   else if(extension==".xlsx")
   {
    await using var source=new MemoryStream();await file.CopyToAsync(source);var workbookBytes=source.ToArray();
    rows=ReadWorksheetRows(workbookBytes);
    imageRows=ReadWorksheetImages(workbookBytes,imageWarnings);
    while(rows.Count<imageRows.Keys.DefaultIfEmpty(0).Max())rows.Add([]);
   }
   else return Results.BadRequest("仅支持 XLSX 或 CSV 文件");
  }
   catch(Exception ex){return Results.BadRequest($"文件“{Path.GetFileName(file.FileName)}”无法读取：{ex.Message}");}
  if(rows.Count==0)return Results.BadRequest("文件没有数据");
  string Header(string value)=>value.Trim().Replace(" ","").Replace("_","").ToUpperInvariant();
  var headers=rows[0].Select((value,index)=>(Key:Header(value),Index:index)).GroupBy(x=>x.Key).ToDictionary(x=>x.Key,x=>x.First().Index);
  int FindHeader(params string[] names)=>names.Where(x=>!string.IsNullOrWhiteSpace(x)).Select(Header).Where(headers.ContainsKey).Select(name=>headers[name]).DefaultIfEmpty(-1).First();
  var fields=await db.ProductFields.Where(x=>x.IsActive).ToListAsync();var fieldColumns=fields.Select(field=>(Field:field,Column:FindHeader(field.Name,field.SystemKey=="sku"?"SKU":"",field.SystemKey=="sku"?"内部SKU":""))).Where(x=>x.Column>=0).ToArray();
  var skuField=fields.FirstOrDefault(x=>x.SystemKey=="sku");var skuColumn=skuField is null?-1:fieldColumns.Where(x=>x.Field.Id==skuField.Id).Select(x=>x.Column).DefaultIfEmpty(-1).First();
  var oeColumn=FindHeader("OE","OE号","OE号码");var customerColumn=FindHeader("客户号","客户编号","CustomerNumber");var errors=new List<ImportErrorDto>();var successfulProducts=new Dictionary<int,(long ProductId,string Sku)>();var success=0;
  for(var index=1;index<rows.Count;index++)
  {
   var row=rows[index];string Cell(int column)=>column>=0&&column<row.Length?row[column].Trim():"";var sku=Cell(skuColumn);
   if(row.All(string.IsNullOrWhiteSpace)&&!imageRows.ContainsKey(index+1))continue;
   try
   {
    if(!string.IsNullOrWhiteSpace(sku)&&await db.Products.AnyAsync(product=>product.Sku==sku))throw new InvalidOperationException("SKU 已存在");
    var fieldValues=fieldColumns.ToDictionary(column=>column.Field.Id,column=>Cell(column.Column));
    var valueError=await ValidateImportedFieldValuesAsync(db,fieldValues);if(valueError is not null)throw new InvalidOperationException(valueError);
    var nameField=fields.FirstOrDefault(field=>field.SystemKey=="name");var productName=nameField is not null&&fieldValues.TryGetValue(nameField.Id,out var importedName)?importedName:sku;
    var now=DateTime.UtcNow;var product=new ProductEntity{Sku=sku,Name=productName,CreatedAtUtc=now,UpdatedAtUtc=now,CreatedByUsername=actor.Value.Name,UpdatedByUsername=actor.Value.Name};
    AddOes(db,product,SplitImportCodes(Cell(oeColumn)));AddCustomerNumbers(db,product,SplitImportCodes(Cell(customerColumn)));db.Products.Add(product);
    await using(var transaction=await db.Database.BeginTransactionAsync()){await db.SaveChangesAsync();await SaveFieldValuesAsync(db,product,fieldValues);await db.SaveChangesAsync();await transaction.CommitAsync();}
    success++;successfulProducts[index+1]=(product.Id,sku);
   }
   catch(Exception ex){db.ChangeTracker.Clear();errors.Add(new(index+1,sku,ex.Message));}
  }
  foreach(var (rowNumber,images) in imageRows)
  {
   var sku=successfulProducts.TryGetValue(rowNumber,out var product)?product.Sku:"";
   if(product.ProductId==0){if(!errors.Any(error=>error.RowNumber==rowNumber))imageWarnings.Add(new(rowNumber,sku,"该行图片没有可关联的产品行"));continue;}
   foreach(var image in images)
   {
    try{await SaveImportedImageAsync(db,config,product.ProductId,product.Sku,image);}
    catch(Exception ex){imageWarnings.Add(new(rowNumber,product.Sku,$"图片导入失败：{ex.Message}"));}
   }
  }
  var warnings=imageWarnings.Select(warning=>successfulProducts.TryGetValue(warning.RowNumber,out var imported)&&string.IsNullOrEmpty(warning.Sku)?warning with{Sku=imported.Sku}:warning).ToArray();
  return Results.Ok(new ImportSummaryDto(success,errors.Count,errors,warnings));
 }

 // 直接读取 Open XML 单元格，避免 ClosedXML 因图片对象名称过长而拒绝整个工作簿。
 private static List<string[]> ReadWorksheetRows(byte[] workbookBytes)
 {
  using var document=SpreadsheetDocument.Open(new MemoryStream(workbookBytes),false);
  var workbookPart=document.WorkbookPart??throw new InvalidDataException("Excel 工作簿缺少工作簿部件");
  var sheet=workbookPart.Workbook.Sheets?.Elements<Sheet>().FirstOrDefault()??throw new InvalidDataException("Excel 文件没有工作表");
  var worksheet=workbookPart.GetPartById(sheet.Id?.Value??throw new InvalidDataException("Excel 工作表缺少关系标识")) as WorksheetPart??throw new InvalidDataException("无法读取 Excel 工作表");
  var sharedStrings=workbookPart.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(item=>item.InnerText).ToArray()??[];
  var sheetRows=worksheet.Worksheet.GetFirstChild<SheetData>()?.Elements<Row>().ToArray()??[];
  var indexedRows=new Dictionary<int,Dictionary<int,string>>();var nextRowNumber=1;
  foreach(var row in sheetRows)
  {
   var rowNumber=checked((int)(row.RowIndex?.Value??(uint)nextRowNumber));nextRowNumber=rowNumber+1;
   var values=new Dictionary<int,string>();
   foreach(var cell in row.Elements<Cell>())
   {
    var reference=cell.CellReference?.Value??"";var columnNumber=0;
    foreach(var character in reference){if(!char.IsAsciiLetter(character))break;columnNumber=columnNumber*26+char.ToUpperInvariant(character)-'A'+1;}
    if(columnNumber==0)continue;
    var cellType=cell.DataType?.Value;var value=cell.CellValue?.Text??"";
    if(cellType==CellValues.SharedString&&int.TryParse(value,out var sharedIndex)&&sharedIndex>=0&&sharedIndex<sharedStrings.Length)value=sharedStrings[sharedIndex];
    else if(cellType==CellValues.InlineString)value=cell.InlineString?.InnerText??"";
    else if(cellType==CellValues.Boolean)value=value=="1"?"TRUE":"FALSE";
    values[columnNumber]=value;
   }
   indexedRows[rowNumber]=values;
  }
  var lastRow=indexedRows.Keys.DefaultIfEmpty(0).Max();var rows=new List<string[]>(lastRow);
  for(var rowNumber=1;rowNumber<=lastRow;rowNumber++)
  {
   indexedRows.TryGetValue(rowNumber,out var cells);var lastColumn=cells?.Keys.DefaultIfEmpty(0).Max()??0;var values=Enumerable.Repeat("",lastColumn).ToArray();
   if(cells is not null)foreach(var (column,value) in cells)values[column-1]=value;
   rows.Add(values);
  }
  return rows;
 }

 // 读取工作表绘图锚点，将每张嵌入图片关联到其起始行。
 private static Dictionary<int,List<ImportedSheetImage>> ReadWorksheetImages(byte[] workbookBytes,List<ImportImageWarningDto> warnings)
 {
  var result=new Dictionary<int,List<ImportedSheetImage>>();
  using var document=SpreadsheetDocument.Open(new MemoryStream(workbookBytes),false);var workbookPart=document.WorkbookPart;var firstSheet=workbookPart?.Workbook.Sheets?.Elements<DocumentFormat.OpenXml.Spreadsheet.Sheet>().FirstOrDefault();var worksheet=firstSheet?.Id?.Value is{} relationship?workbookPart!.GetPartById(relationship) as WorksheetPart:null;var drawing=worksheet?.DrawingsPart?.WorksheetDrawing;if(drawing is null)return result;
  foreach(var anchor in drawing.ChildElements)
  {
   var picture=anchor.Descendants<Xdr.Picture>().FirstOrDefault();if(picture is null)continue;
   var marker=anchor switch{Xdr.TwoCellAnchor two=>two.FromMarker,Xdr.OneCellAnchor one=>one.FromMarker,_=>null};
   if(marker is null||!int.TryParse(marker.RowId?.Text,out var zeroBasedRow)||picture.BlipFill?.Blip?.Embed?.Value is not{} relationshipId){warnings.Add(new(0,"","存在无法读取锚点的图片"));continue;}
   var rowNumber=zeroBasedRow+1;
   try
   {
    if(worksheet!.DrawingsPart!.GetPartById(relationshipId) is not ImagePart part)throw new InvalidDataException("图片关系无效");
    using var stream=part.GetStream();using var buffer=new MemoryStream();stream.CopyTo(buffer);var contentType=part.ContentType;var imageExtension=contentType switch{"image/jpeg"=>".jpg","image/png"=>".png","image/webp"=>".webp",_=>throw new InvalidDataException("仅支持 JPG、PNG、WEBP 图片")};
    if(!result.TryGetValue(rowNumber,out var list))result[rowNumber]=list=[];list.Add(new(rowNumber,buffer.ToArray(),contentType,imageExtension));
   }
   catch(Exception ex){warnings.Add(new(rowNumber,"",ex.Message));result.TryAdd(rowNumber,[]);}
  }
  return result;
 }

 private static async Task SaveImportedImageAsync(ResourceDb db,ServerConfig config,long productId,string sku,ImportedSheetImage image)
 {
  var root=Path.GetFullPath(config.NasPath);var now=DateTime.UtcNow;var directory=Path.Combine(root,now.ToString("yyyy"),now.ToString("MM"));Directory.CreateDirectory(directory);
  var fileSku=string.IsNullOrWhiteSpace(sku)?"NO-SKU":System.Text.RegularExpressions.Regex.Replace(sku,@"[^A-Za-z0-9_-]","_");var fileName=$"{fileSku}_{now:yyyyMMddTHHmmssfffZ}_{Guid.NewGuid():N}{image.Extension}";var path=Path.Combine(directory,fileName);
  await File.WriteAllBytesAsync(path,image.Bytes);
  var entity=new ProductImageEntity{ProductId=productId,SourceType="Nas",Location=Path.GetRelativePath(root,path),OriginalName=fileName,ContentType=image.ContentType,FileSize=image.Bytes.LongLength,IsPrimary=!await db.Images.AnyAsync(existing=>existing.ProductId==productId),CreatedAtUtc=now};db.Images.Add(entity);
  try{await db.SaveChangesAsync();}catch{try{File.Delete(path);}catch{}throw;}
 }
 private static string[] SplitImportCodes(string value)=>OeQueryParser.Split(value);
 private static Expression<Func<ProductEntity,bool>> BuildProductSearchPredicate(string pattern,string[] selected,long[] customIds,string[] oeTerms)
 {
  Expression<Func<ProductEntity,bool>> fields=p=>(selected.Contains("name")&&EF.Functions.Like(p.Name,pattern))||(selected.Contains("sku")&&EF.Functions.Like(p.Sku,pattern))||(selected.Contains("brand")&&p.Brand!=null&&EF.Functions.Like(p.Brand.Name,pattern))||(customIds.Length>0&&p.FieldValues.Any(v=>customIds.Contains(v.FieldId)&&v.Field.IsActive&&EF.Functions.Like(v.Value,pattern)));
  var parameter=Expression.Parameter(typeof(ProductEntity),"product");
  var body=new ParameterReplaceVisitor(fields.Parameters[0],parameter).Visit(fields.Body)!;
  if(selected.Contains("oe"))
  {
   Expression oeBody=Expression.Constant(false);
   foreach(var term in oeTerms)
   {
    var oePattern="%"+term+"%";
    Expression<Func<ProductEntity,bool>> match=p=>p.Oes.Any(link=>EF.Functions.Like(link.Oe.MatchKey,oePattern));
    oeBody=Expression.OrElse(oeBody,new ParameterReplaceVisitor(match.Parameters[0],parameter).Visit(match.Body)!);
   }
   body=Expression.OrElse(body,oeBody);
  }
  if(selected.Contains("customer"))
  {
   Expression customerBody=Expression.Constant(false);
   foreach(var term in oeTerms)
   {
    var customerPattern="%"+term+"%";
    Expression<Func<ProductEntity,bool>> match=p=>p.CustomerNumbers.Any(link=>EF.Functions.Like(link.CustomerNumber.MatchKey,customerPattern));
    customerBody=Expression.OrElse(customerBody,new ParameterReplaceVisitor(match.Parameters[0],parameter).Visit(match.Body)!);
   }
   body=Expression.OrElse(body,customerBody);
  }
  return Expression.Lambda<Func<ProductEntity,bool>>(body,parameter);
 }
 private sealed class ParameterReplaceVisitor(ParameterExpression source,ParameterExpression target):ExpressionVisitor
 {
  protected override Expression VisitParameter(ParameterExpression node)=>node==source?target:base.VisitParameter(node);
 }
 private static async Task<IResult> QueryOperationLogsAsync(HttpRequest request,ResourceDb db,DateOnly? from,DateOnly? to,string? username,string? module,string? actionType,int? page,int? pageSize)
 {
  if(Auth(request)is null)return Results.Unauthorized();if(!await HasPermissionAsync(request,db,"operationLogs.view"))return Results.StatusCode(403);
  var currentPage=Math.Max(1,page??1);var size=new[]{20,50,100,200}.Contains(pageSize??50)?pageSize??50:50;var query=db.OperationLogs.AsNoTracking().AsQueryable();
  if(from.HasValue){var start=DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue),DateTimeKind.Local).ToUniversalTime();query=query.Where(log=>log.OccurredAtUtc>=start);}
  if(to.HasValue){var end=DateTime.SpecifyKind(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue),DateTimeKind.Local).ToUniversalTime();query=query.Where(log=>log.OccurredAtUtc<end);}
  if(!string.IsNullOrWhiteSpace(username)){var term="%"+username.Trim()+"%";query=query.Where(log=>EF.Functions.Like(log.Username,term)||EF.Functions.Like(log.DisplayName,term));}
  if(!string.IsNullOrWhiteSpace(module))query=query.Where(log=>log.Module==module);if(!string.IsNullOrWhiteSpace(actionType))query=query.Where(log=>log.ActionType==actionType);
  var total=await query.CountAsync();var items=await query.OrderByDescending(log=>log.OccurredAtUtc).ThenByDescending(log=>log.Id).Skip((currentPage-1)*size).Take(size).Select(log=>new OperationLogRowDto(log.Id,log.OccurredAtUtc,log.Username,log.DisplayName,log.IpAddress,log.Module,log.ActionType,log.ObjectType,log.ObjectId,log.ObjectName,log.Summary)).ToArrayAsync();return Results.Ok(new OperationLogPageDto(total,currentPage,size,items));
 }

 private static async Task<IResult> GetOperationLogAsync(long id,HttpRequest request,ResourceDb db)
 {
  if(Auth(request)is null)return Results.Unauthorized();if(!await HasPermissionAsync(request,db,"operationLogs.view"))return Results.StatusCode(403);var log=await db.OperationLogs.AsNoTracking().FirstOrDefaultAsync(item=>item.Id==id);if(log is null)return Results.NotFound();var row=new OperationLogRowDto(log.Id,log.OccurredAtUtc,log.Username,log.DisplayName,log.IpAddress,log.Module,log.ActionType,log.ObjectType,log.ObjectId,log.ObjectName,log.Summary);return Results.Ok(new OperationLogDetailDto(row,log.BeforeJson,log.AfterJson));
 }

  private static string[] AllPermissions()=>["dashboard.view","productSearch.view","productArchive.view","productArchive.create","productArchive.edit","productArchive.delete","categoryArchive.view","categoryArchive.create","categoryArchive.edit","categoryArchive.delete","categoryArchive.deleteUsedFields","developmentArchive.view","developmentArchive.create","developmentArchive.edit","developmentArchive.delete","developmentCategoryArchive.view","developmentCategoryArchive.create","developmentCategoryArchive.edit","developmentCategoryArchive.delete","developmentCategoryArchive.deleteUsedFields","numbering.view","numbering.create","batchQuery.view","batchQuery.export","batchQuery.configureExport","operationLogs.view"];
 private static string[] EffectivePermissions(UserEntity user){if(user.Username.Equals("admin",StringComparison.OrdinalIgnoreCase)||user.IsAdministrator)return AllPermissions();var merged=new HashSet<string>(StringComparer.Ordinal);void Add(string permission){switch(permission){case "products":merged.Add("productSearch.view");break;case "productArchive":foreach(var action in new[]{"view","create","edit","delete"})merged.Add("productArchive."+action);break;case "categoryArchive":foreach(var action in new[]{"view","create","edit","delete"})merged.Add("categoryArchive."+action);break;default:merged.Add(permission);break;}}foreach(var permission in JsonSerializer.Deserialize<string[]>(user.PermissionsJson)??[])Add(permission);if(user.AssignedRole is not null)foreach(var permission in JsonSerializer.Deserialize<string[]>(user.AssignedRole.PermissionsJson)??[])Add(permission);return merged.ToArray();}
 private static RoleDto ToRoleDto(RoleEntity role)=>new(role.Id,role.Name,role.IsSystemRole,JsonSerializer.Deserialize<string[]>(role.PermissionsJson)??[]);
 private static UserDto ToUserDto(UserEntity user)=>new(user.Id,user.Username,user.DisplayName,user.AssignedRole?.Name??user.Role,user.RoleId,user.IsAdministrator,user.IsActive,EffectivePermissions(user),JsonSerializer.Deserialize<string[]>(user.PermissionsJson)??[]);
 private static async Task<UserDto> ToUserDtoAsync(ResourceDb db,UserEntity user){await db.Entry(user).Reference(x=>x.AssignedRole).LoadAsync();return ToUserDto(user);}
 private static async Task<string[]> SearchFieldKeysAsync(ResourceDb db)
 {
  var fields=await db.ProductFields.AsNoTracking().Where(x=>x.IsActive&&x.SystemKey!="name").OrderBy(x=>x.Id).Select(x=>new{x.Id,x.SystemKey}).ToArrayAsync();
  return ["oe","customer",..fields.Select(x=>"field:"+x.Id)];
 }
  private static async Task<ProductListColumnDto[]> ListColumnsAsync(ResourceDb db,bool development=false){if(development){var skuSetting=await db.ApplicationSettings.AsNoTracking().FirstOrDefaultAsync(item=>item.Key=="DevelopmentSkuLabel");var columns=new List<ProductListColumnDto>{new("sku",string.IsNullOrWhiteSpace(skuSetting?.Value)?"SKU":skuSetting.Value,false),new("developmentStage","开发阶段",false),new("isActive","状态",false),new("createdAt","创建时间",false),new("updatedAt","修改时间",false),new("createdBy","创建人",false),new("updatedBy","修改人",false)};columns.AddRange(await db.DevelopmentFields.Where(field=>field.IsActive&&field.Type!="Milestone").OrderBy(field=>field.Id).Select(field=>new ProductListColumnDto("field:"+field.Id,field.Name,true)).ToListAsync());return columns.ToArray();}var productColumns=await db.ProductFields.Where(x=>x.IsActive&&x.SystemKey!=null&&x.SystemKey!="name").OrderBy(x=>x.Id).Select(x=>new ProductListColumnDto(x.SystemKey!,x.Name,false)).ToListAsync();productColumns.Add(new("oe","OE 号",false));productColumns.Add(new("customer","客户号",false));productColumns.AddRange([new("isActive","状态",false),new("createdAt","创建时间",false),new("updatedAt","修改时间",false),new("createdBy","创建人",false),new("updatedBy","修改人",false)]);productColumns.AddRange(await db.ProductFields.Where(x=>x.IsActive&&x.SystemKey==null).OrderBy(x=>x.Id).Select(x=>new ProductListColumnDto("field:"+x.Id,x.Name,true)).ToListAsync());return productColumns.ToArray();}
 private static async Task<bool> IsAdministratorAsync(HttpRequest request,ResourceDb db){var actor=Auth(request);if(actor is null)return false;return await db.Users.AsNoTracking().AnyAsync(x=>x.Id==actor.Value.Id&&x.IsActive&&(x.IsAdministrator||x.Username=="admin"));}
 private static async Task<bool> HasPermissionAsync(HttpRequest request,ResourceDb db,string permission){var actor=Auth(request);if(actor is null)return false;var user=await db.Users.AsNoTracking().Include(x=>x.AssignedRole).FirstOrDefaultAsync(x=>x.Id==actor.Value.Id&&x.IsActive);return user is not null&&EffectivePermissions(user).Contains(permission,StringComparer.Ordinal);}
 // 产品维护者需要读取档案表单中的品牌和自定义字段选项。
 private static async Task<bool> HasRelatedPermissionAsync(HttpRequest request,ResourceDb db,string permission){if(request.Method is not("GET" or "HEAD"))return false;var path=request.Path.Value??"";if(permission=="categoryArchive.view"&&(path.StartsWith("/api/dictionaries/",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/api/product-fields",StringComparison.OrdinalIgnoreCase)))return await HasPermissionAsync(request,db,"productArchive.create")||await HasPermissionAsync(request,db,"productArchive.edit");if(permission=="productSearch.view"&&path.StartsWith("/api/products/",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith("/export",StringComparison.OrdinalIgnoreCase))return await HasPermissionAsync(request,db,"productArchive.view");return false;}
 private static (long Id,string Name,string Role)? Auth(HttpRequest r){if(r.HttpContext.RequestServices.GetService(typeof(ConcurrentDictionary<string,(long Id,string Name,string Role)>)) is not ConcurrentDictionary<string,(long Id,string Name,string Role)> s)return null;return s.TryGetValue(Token(r),out var a)?a:null;}
 private static string Token(HttpRequest r)=>r.Headers.Authorization.ToString().Replace("Bearer ","",StringComparison.OrdinalIgnoreCase).Trim();
 private static IQueryable<ProductEntity> ProductQuery(ResourceDb db)=>db.Products.Include(x=>x.Brand).Include(x=>x.Category).Include(x=>x.Oes).ThenInclude(x=>x.Oe).Include(x=>x.CustomerNumbers).ThenInclude(x=>x.CustomerNumber).Include(x=>x.Images).Include(x=>x.FieldValues).ThenInclude(x=>x.Field);
 // 保存前验证自定义字段，避免无效选项造成基础产品已写入但字段值失败。

  // 将用户输入的编号标准化后按键去重，保留第一种原始展示写法。
  private static Dictionary<string,string> NormalizeProductNumbers(IEnumerable<string>? values){var result=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var raw in values??[]){if(string.IsNullOrWhiteSpace(raw))continue;var normalized=OeNormalizer.Normalize(raw);if(normalized.Key.Length>0)result.TryAdd(normalized.Key,raw.Trim());}return result;}
  private static bool ProductNumbersEqual(IEnumerable<(string Key,string Original)> existing,Dictionary<string,string> incoming){var old=existing.ToDictionary(item=>item.Key,item=>item.Original,StringComparer.Ordinal);return old.Count==incoming.Count&&old.All(pair=>incoming.TryGetValue(pair.Key,out var value)&&string.Equals(pair.Value,value,StringComparison.Ordinal));}
  private static async Task ApplyProductOesAsync(ResourceDb db,ProductEntity product,Dictionary<string,ProductOeEntity> existing,Dictionary<string,string> incoming){foreach(var pair in existing){if(!incoming.TryGetValue(pair.Key,out var raw)){db.ProductOes.Remove(pair.Value);continue;}pair.Value.OriginalValue=raw;}foreach(var pair in incoming.Where(pair=>!existing.ContainsKey(pair.Key))){var oe=db.Oes.Local.FirstOrDefault(item=>item.MatchKey==pair.Key)??await db.Oes.FirstOrDefaultAsync(item=>item.MatchKey==pair.Key);if(oe is null){var normalized=OeNormalizer.Normalize(pair.Value);oe=new OeEntity{StandardValue=normalized.Standard,MatchKey=normalized.Key};db.Oes.Add(oe);await db.SaveChangesAsync();}db.ProductOes.Add(new ProductOeEntity{ProductId=product.Id,OeId=oe.Id,OriginalValue=pair.Value});}}
  private static async Task ApplyProductCustomersAsync(ResourceDb db,ProductEntity product,Dictionary<string,ProductCustomerNumberEntity> existing,Dictionary<string,string> incoming){foreach(var pair in existing){if(!incoming.TryGetValue(pair.Key,out var raw)){db.ProductCustomerNumbers.Remove(pair.Value);continue;}pair.Value.OriginalValue=raw;}foreach(var pair in incoming.Where(pair=>!existing.ContainsKey(pair.Key))){var customer=db.CustomerNumbers.Local.FirstOrDefault(item=>item.MatchKey==pair.Key)??await db.CustomerNumbers.FirstOrDefaultAsync(item=>item.MatchKey==pair.Key);if(customer is null){var normalized=OeNormalizer.Normalize(pair.Value);customer=new CustomerNumberEntity{StandardValue=normalized.Standard,MatchKey=normalized.Key};db.CustomerNumbers.Add(customer);await db.SaveChangesAsync();}db.ProductCustomerNumbers.Add(new ProductCustomerNumberEntity{ProductId=product.Id,CustomerNumberId=customer.Id,OriginalValue=pair.Value});}}
  private static async Task RemoveUnusedProductNumbersAsync(ResourceDb db,IEnumerable<long> oeIds,IEnumerable<long> customerIds){var oeKeys=oeIds.Distinct().ToArray();if(oeKeys.Length>0){var unused=await db.Oes.Where(item=>oeKeys.Contains(item.Id)&&!item.Products.Any()).ToListAsync();db.Oes.RemoveRange(unused);}var customerKeys=customerIds.Distinct().ToArray();if(customerKeys.Length>0){var unused=await db.CustomerNumbers.Where(item=>customerKeys.Contains(item.Id)&&!item.Products.Any()).ToListAsync();db.CustomerNumbers.RemoveRange(unused);}}
  private static OperationLogEntity CreateProductChangeLog(OperationAuditActor actor,long id,string sku,Dictionary<string,object?> before,Dictionary<string,object?> after){var username=actor.Username??"";var display=string.IsNullOrWhiteSpace(actor.DisplayName)?username:actor.DisplayName;var changed=before.Keys.ToArray();var summary=$"{display} 修改了产品档案「{sku}」：{string.Join("、",changed)}";if(summary.Length>950)summary=summary[..950]+"…";return new OperationLogEntity{OccurredAtUtc=DateTime.UtcNow,UserId=actor.UserId,Username=username,DisplayName=display,IpAddress=actor.IpAddress,Module="产品资料",ActionType="修改",ObjectType="ProductEntity",ObjectId=id.ToString(System.Globalization.CultureInfo.InvariantCulture),ObjectName=sku,Summary=summary,BeforeJson=System.Text.Json.JsonSerializer.Serialize(before),AfterJson=System.Text.Json.JsonSerializer.Serialize(after)};}
  private static string FormatProductAuditValue(object? value)=>value switch{null or ""=>"未设置",bool enabled=>enabled?"启用":"停用",DateOnly date=>date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),DateTime date=>date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),_=>Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture)??"未设置"};

 private static async Task<Dictionary<long,string>> ResolveFieldValuesAsync(ResourceDb db,ProductSaveRequest request)
 {
  var fields=await db.ProductFields.ToListAsync();var values=new Dictionary<long,string>();
  if(request.FieldValuesById is not null)foreach(var pair in request.FieldValuesById)if(long.TryParse(pair.Key,out var id))values[id]=pair.Value;
  if(request.CustomFields is not null)foreach(var pair in request.CustomFields){var field=fields.FirstOrDefault(x=>x.Name==pair.Key);if(field is not null&&!values.ContainsKey(field.Id))values[field.Id]=pair.Value;}
  foreach(var field in fields){var legacy=field.SystemKey switch{"sku"=>request.Sku,"name"=>request.Name,"brand"=>request.Brand,"description"=>request.Description,_=>null};if(legacy is not null&&!values.ContainsKey(field.Id))values[field.Id]=legacy;}
  return values;
 }
 private static async Task<string?> ValidateFieldValuesAsync(ResourceDb db,IReadOnlyDictionary<long,string> values)
 {
  var fields=await db.ProductFields.Include(x=>x.Options).ToListAsync();
   foreach(var field in fields.Where(x=>x.SystemKey=="sku"&&x.IsActive)){if(!values.TryGetValue(field.Id,out var value)||string.IsNullOrWhiteSpace(value))return $"字段“{field.Name}”不能为空";}
  foreach(var pair in values.Where(x=>!string.IsNullOrWhiteSpace(x.Value))){var field=fields.FirstOrDefault(x=>x.Id==pair.Key&&x.IsActive);if(field is null)return $"字段 ID {pair.Key} 不存在或已停用";if(pair.Value.Trim().Length>2000)return $"字段“{field.Name}”的内容不能超过 2000 个字符";if(field.Type=="Select"&&!field.Options.Any(x=>x.IsActive&&x.Name==pair.Value.Trim()))return $"字段“{field.Name}”的选项无效";}
  return null;
 }
  private static async Task<string?> ValidateImportedFieldValuesAsync(ResourceDb db,IReadOnlyDictionary<long,string> values)
  {
   var fields=await db.ProductFields.Include(x=>x.Options).ToListAsync();
   foreach(var pair in values.Where(pair=>!string.IsNullOrWhiteSpace(pair.Value)))
   {
    var field=fields.FirstOrDefault(candidate=>candidate.Id==pair.Key&&candidate.IsActive);if(field is null)return $"字段 ID {pair.Key} 不存在或已停用";
    var value=pair.Value.Trim();if(value.Length>2000)return $"字段“{field.Name}”的内容不能超过 2000 个字符";
    if(field.Type=="Select"&&!field.Options.Any(option=>option.IsActive&&option.Name==value))return $"字段“{field.Name}”的选项无效";
   }
   return null;
  }
 private static async Task SaveFieldValuesAsync(ResourceDb db,ProductEntity product,IReadOnlyDictionary<long,string> values)
 {
  var fields=await db.ProductFields.Where(x=>x.IsActive).ToDictionaryAsync(x=>x.Id);foreach(var pair in values.Where(x=>!string.IsNullOrWhiteSpace(x.Value))){if(!fields.TryGetValue(pair.Key,out var field))continue;var value=pair.Value.Trim();db.ProductFieldValues.Add(new ProductFieldValueEntity{ProductId=product.Id,FieldId=field.Id,Value=value});switch(field.SystemKey){case "sku":product.Sku=value;break;case "name":product.Name=value;break;case "description":product.Description=value;break;case "brand":var brandId=await db.Brands.Where(x=>x.Name==value).Select(x=>(long?)x.Id).FirstOrDefaultAsync();product.BrandId=brandId;break;}}
 }
 private static async Task<string?> ValidateDictionaryAsync(ResourceDb db,ProductSaveRequest r){if(!string.IsNullOrWhiteSpace(r.Brand)&&!await db.Brands.AnyAsync(x=>x.Name==r.Brand&&x.IsActive))return $"品牌“{r.Brand}”不存在或已停用，请由管理员先维护字典";if(!string.IsNullOrWhiteSpace(r.Category)&&!await db.Categories.AnyAsync(x=>x.Name==r.Category&&x.IsActive))return $"类别“{r.Category}”不存在或已停用，请由管理员先维护字典";return null;}
 private static async Task SetDictionary(ResourceDb db,ProductEntity e,ProductSaveRequest r){e.BrandId=string.IsNullOrWhiteSpace(r.Brand)?null:await db.Brands.Where(x=>x.Name==r.Brand&&x.IsActive).Select(x=>(long?)x.Id).FirstOrDefaultAsync();e.CategoryId=string.IsNullOrWhiteSpace(r.Category)?null:await db.Categories.Where(x=>x.Name==r.Category&&x.IsActive).Select(x=>(long?)x.Id).FirstOrDefaultAsync();}
 private static void AddOes(ResourceDb db,ProductEntity p,IEnumerable<string>? values){if(values is null)return;foreach(var raw in values.Where(x=>!string.IsNullOrWhiteSpace(x))){var n=OeNormalizer.Normalize(raw);if(n.Key.Length==0||p.Oes.Any(x=>x.Oe.MatchKey==n.Key))continue;var oe=db.Oes.Local.FirstOrDefault(x=>x.MatchKey==n.Key);if(oe is null){oe=db.Oes.FirstOrDefault(x=>x.MatchKey==n.Key);if(oe is null){oe=new OeEntity{StandardValue=n.Standard,MatchKey=n.Key};db.Oes.Add(oe);}}p.Oes.Add(new ProductOeEntity{Product=p,Oe=oe,OriginalValue=raw.Trim()});}}
 private static void AddCustomerNumbers(ResourceDb db,ProductEntity product,IEnumerable<string>? values){if(values is null)return;var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var raw in values.Where(x=>!string.IsNullOrWhiteSpace(x))){var normalized=OeNormalizer.Normalize(raw);if(normalized.Key.Length==0||!seen.Add(normalized.Key))continue;var entity=db.CustomerNumbers.Local.FirstOrDefault(x=>x.MatchKey==normalized.Key)??db.CustomerNumbers.FirstOrDefault(x=>x.MatchKey==normalized.Key);if(entity is null){entity=new CustomerNumberEntity{StandardValue=normalized.Standard,MatchKey=normalized.Key};db.CustomerNumbers.Add(entity);}product.CustomerNumbers.Add(new ProductCustomerNumberEntity{Product=product,CustomerNumber=entity,OriginalValue=raw.Trim()});}}
}
