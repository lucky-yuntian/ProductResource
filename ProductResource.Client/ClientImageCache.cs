using System.Collections.Concurrent;
using System.Net.Http;
using System.IO;
using System.Windows.Media.Imaging;

namespace ProductResource.Client;

// 登录会话内按图片 ID 复用下载内容，并合并同时发起的重复请求。
public sealed class ClientImageCache
{
    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]>>> _images = new(StringComparer.Ordinal);

    public async Task<byte[]> GetBytesAsync(HttpClient client, long imageId, bool development = false)
    {
        var route = development ? "api/development/images" : "api/images";
        var key = $"{route}/{imageId}";
        var image = _images.GetOrAdd(key, _ => new Lazy<Task<byte[]>>(
            () => client.GetByteArrayAsync(key), LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            return await image.Value;
        }
        catch
        {
            _images.TryRemove(new KeyValuePair<string, Lazy<Task<byte[]>>>(key, image));
            throw;
        }
    }

    public async Task<BitmapImage> GetBitmapAsync(HttpClient client, long imageId, int decodePixelWidth = 0, bool development = false)
    {
        var bytes = await GetBytesAsync(client, imageId, development);
        using var stream = new MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodePixelWidth > 0) bitmap.DecodePixelWidth = decodePixelWidth;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public void Clear() => _images.Clear();
}
