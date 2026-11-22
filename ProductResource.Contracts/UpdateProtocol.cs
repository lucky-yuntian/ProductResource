using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace ProductResource.Contracts;

// 与更新中心及参考插件保持相同的发布清单协议。
public sealed record UpdateManifest(string ReleaseId, string Version, string PackageType, string FileName, bool Mandatory,
    long FileSize, string Sha256, string Signature, string DownloadUrl, DateTimeOffset PublishedAt, string? ReleaseNotes);

public sealed class UpdateProtocol(HttpClient http)
{
    public const string Address = "http://192.168.110.53:5189";
    public const string ClientId = "product-resource-client";
    public const string ClientVersion = "1.0.3";
    public const string ServerId = "product-resource-server";
    public const string ServerVersion = "1.0.3";

    public static string VersionFor(string appId) => appId switch
    {
        ClientId => ClientVersion,
        ServerId => ServerVersion,
        _ => throw new ArgumentOutOfRangeException(nameof(appId), "未知的更新应用 ID")
    };

    public static string BuildCheckUrl(string appId, string version, string channel = "stable")
    {
        if (channel is not ("stable" or "test")) throw new ArgumentException("更新渠道无效");
        var architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        return $"{Address}/api/v1/updates/check?appId={Uri.EscapeDataString(appId)}&platform=Windows&architecture={architecture}&currentVersion={Uri.EscapeDataString(version)}&channel={channel}&cacheBust={Guid.NewGuid():N}";
    }

    public async Task<UpdateManifest?> CheckAsync(string appId, string version, string channel = "stable", CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildCheckUrl(appId, version, channel));
        request.Headers.CacheControl = new() { NoCache = true, NoStore = true };
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent) return null;
        response.EnsureSuccessStatusCode();
        var manifest = await response.Content.ReadFromJsonAsync<UpdateManifest>(cancellationToken) ?? throw new InvalidDataException("更新清单为空");
        Validate(manifest);
        return manifest;
    }

    public static Uri ResolveDownload(string url)
    {
        var resolved = new Uri(new Uri(Address + "/"), url);
        if (resolved.Scheme == Uri.UriSchemeHttps) return resolved;
        if (resolved.Scheme == Uri.UriSchemeHttp && IsPrivateIpAddress(resolved.Host)) return resolved;
        throw new InvalidDataException("更新包必须使用 HTTPS，或使用 HTTP 内网 IP 地址下载");
    }

    private static bool IsPrivateIpAddress(string host)
    {
        if (!IPAddress.TryParse(host, out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 10 ||
                   bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
                   bytes[0] == 192 && bytes[1] == 168;
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv6UniqueLocal;
    }

    public static void Validate(UpdateManifest manifest)
    {
        if (!string.Equals(manifest.PackageType, "windows-setup-exe", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(manifest.FileName) || !manifest.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            manifest.FileSize <= 0 || manifest.Sha256?.Length != 64 || string.IsNullOrWhiteSpace(manifest.Signature) ||
            !System.Version.TryParse(manifest.Version, out _))
            throw new InvalidDataException("更新清单缺少有效的版本、安装包、大小、哈希或签名");
        _ = ResolveDownload(manifest.DownloadUrl);
    }

    // 必须同时校验大小、SHA-256 和 RSA 签名，任意一步失败都不运行安装程序。
    public static async Task VerifyAsync(string path, UpdateManifest manifest, string publicKey)
    {
        Validate(manifest);
        if (new FileInfo(path).Length != manifest.FileSize) throw new InvalidDataException("安装包大小校验失败");
        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        if (!string.Equals(hash, manifest.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("安装包 SHA-256 校验失败");
        stream.Position = 0;
        using var rsa = RSA.Create();
        rsa.ImportFromPem(publicKey);
        if (!rsa.VerifyData(stream, Convert.FromBase64String(manifest.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new CryptographicException("安装包签名校验失败");
    }
}
