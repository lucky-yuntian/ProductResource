using System.Collections.Concurrent;
using System.Net.Http;
using System.IO;
using System.Windows.Media.Imaging;

namespace ProductResource.Client;

// 登录会话内按图片 ID 复用下载内容，并合并同时发起的重复请求。
public sealed class ClientImageCache
{
    private readonly ConcurrentDictionary<long, Lazy<Task<byte[]>>> _images = new();

    public async Task<byte[]> GetBytesAsync(HttpClient client, long imageId)
    {
        var image = _images.GetOrAdd(imageId, id => new Lazy<Task<byte[]>>(
            () => client.GetByteArrayAsync($"api/images/{id}"), LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            return await image.Value;
        }
        catch
        {
            _images.TryRemove(new KeyValuePair<long, Lazy<Task<byte[]>>>(imageId, image));
            throw;
        }
    }

    public async Task<BitmapImage> GetBitmapAsync(HttpClient client, long imageId, int decodePixelWidth = 0)
    {
        var bytes = await GetBytesAsync(client, imageId);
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
