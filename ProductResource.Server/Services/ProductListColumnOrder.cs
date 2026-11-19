namespace ProductResource.Server.Services;

public static class ProductListColumnOrder
{
    // 保留用户勾选列的顺序，并去除重复列。
    public static string[] DistinctInOrder(IEnumerable<string> columns) =>
        columns.Distinct(StringComparer.Ordinal).ToArray();
}
