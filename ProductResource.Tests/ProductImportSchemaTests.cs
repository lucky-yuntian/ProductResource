using Microsoft.EntityFrameworkCore;
using ProductResource.Server.Services;

namespace ProductResource.Tests;

public sealed class ProductImportSchemaTests
{
    [Fact]
    public void ProductSkuUniqueIndex_ExcludesEmptyValues()
    {
        var options = new DbContextOptionsBuilder<ResourceDb>()
            .UseSqlServer("Server=(local);Database=SchemaOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options;

        using var db = new ResourceDb(options);
        var skuIndex = db.Model.FindEntityType(typeof(ProductEntity))!
            .GetIndexes()
            .Single(index => index.Properties.Single().Name == nameof(ProductEntity.Sku));

        Assert.True(skuIndex.IsUnique);
        Assert.Equal("[Sku] <> N''", skuIndex.GetFilter());
    }
}
