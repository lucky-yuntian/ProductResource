using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ProductResource.Contracts;

namespace ProductResource.Updates;

// 此文件链接到双端项目，协议共用，应用标识及程序集版本各自独立。
public static class UpdateIntegration
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static bool _busy;
    private const string ApplyArgument = "--apply-resource-update";
    public static void Attach(Window owner, string appId)
    {
        owner.Title += $"  v{UpdateProtocol.VersionFor(appId)}";
        owner.Loaded += async (_, _) => await CheckAsync(owner, appId, false);
    }

    public static async Task CheckAsync(Window owner, string appId, bool manual)
    {
        if (_busy) return;
        _busy = true;
        Window? progress = null;
        try
        {
            var protocol = new UpdateProtocol(Http);
            var currentVersion = UpdateProtocol.VersionFor(appId);
            var manifest = await protocol.CheckAsync(appId, currentVersion);
            if (manifest is null && manual)
            {
                if (MessageBox.Show(owner, "当前无可用正式版更新，是否检查测试版？", "检查更新", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    manifest = await protocol.CheckAsync(appId, currentVersion, "test");
                else return;
            }
            if (manifest is null) { if (manual) MessageBox.Show(owner, "当前无可用更新。", "检查更新"); return; }
            var prompt = $"发现版本 {manifest.Version}（当前 {currentVersion}）\n{manifest.ReleaseNotes}\n\n下载完成并校验后将退出本程序，启动安装程序。";
            if (manifest.Mandatory) MessageBox.Show(owner, prompt + "\n此更新为必需更新。", "程序更新", MessageBoxButton.OK, MessageBoxImage.Warning);
            else if (MessageBox.Show(owner, prompt + "是否继续？", "程序更新", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;

            var status = new TextBlock { Text = "正在下载更新包…", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) };
            progress = new Window { Owner = owner, Title = "程序更新", Width = 420, Height = 150, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = status };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            progress.Closing += (_, args) =>
            {
                if (manifest.Mandatory) args.Cancel = true;
                else cancellation.Cancel();
            };
            progress.Show();
            var work = Path.Combine(Path.GetTempPath(), "ProductResourceUpdates", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var package = Path.Combine(work, "update-setup.exe");
            try
            {
                // 流式下载并限制实际大小，避免错误响应占满磁盘。
                using var download = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
                using var response = await download.GetAsync(UpdateProtocol.ResolveDownload(manifest.DownloadUrl), HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
                response.EnsureSuccessStatusCode();
                await using (var source = await response.Content.ReadAsStreamAsync(cancellation.Token))
                await using (var target = File.Create(package))
                {
                    var buffer = new byte[128 * 1024]; long total = 0; int count;
                    while ((count = await source.ReadAsync(buffer, cancellation.Token)) > 0)
                    {
                        total += count;
                        if (total > manifest.FileSize) throw new InvalidDataException("下载文件超过清单大小");
                        await target.WriteAsync(buffer.AsMemory(0, count), cancellation.Token);
                        status.Text = $"正在下载：{total * 100d / manifest.FileSize:F0}%";
                    }
                }
                status.Text = "正在校验大小、SHA-256 和签名…";
                var publicKey = await Http.GetStringAsync(UpdateProtocol.Address + "/api/v1/signing-key", cancellation.Token);
                await UpdateProtocol.VerifyAsync(package, manifest, publicKey);
                cancellation.Token.ThrowIfCancellationRequested();
                // 将更新执行器及运行依赖复制到临时目录，安装时不占用原程序文件。
                var runner = Path.Combine(work, "runner");
                CopyRuntime(AppContext.BaseDirectory, runner);
                var task = new InstallTask(package, AppContext.BaseDirectory, Environment.ProcessId, manifest, publicKey);
                var taskPath = Path.Combine(work, "task.json");
                await File.WriteAllTextAsync(taskPath, JsonSerializer.Serialize(task), Encoding.UTF8, cancellation.Token);
                var exeName = Assembly.GetEntryAssembly()!.GetName().Name + ".exe";
                var start = new ProcessStartInfo(Path.Combine(runner, exeName)) { UseShellExecute = false, WorkingDirectory = runner };
                start.ArgumentList.Add(ApplyArgument); start.ArgumentList.Add(taskPath);
                if (Process.Start(start) is null) throw new InvalidOperationException("无法启动更新执行器");
            }
            catch { try { File.Delete(package); } catch { } throw; }
            progress.Close(); progress = null;
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException) { if (manual) MessageBox.Show(owner, "更新已取消或连接超时，可再次检查更新。", "程序更新"); }
        catch (Exception ex)
        {
            // 自动检查失败只写日志，不打断登录和服务启动。
            if (manual || progress is not null) MessageBox.Show(owner, "更新失败：" + ex.Message, "程序更新", MessageBoxButton.OK, MessageBoxImage.Warning);
            Trace.WriteLine("更新失败：" + ex);
        }
        finally { progress?.Close(); _busy = false; }
    }

    public static bool TryRunInstaller(Application app, string[] args)
    {
        if (args.Length != 2 || args[0] != ApplyArgument) return false;
        app.StartupUri = null;
        var text = new TextBlock { Text = "正在等待原程序退出…", Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap };
        var window = new Window { Title = "产品资源管理更新", Width = 520, Height = 200, Content = text, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        window.Loaded += async (_, _) =>
        {
            try
            {
                var task = JsonSerializer.Deserialize<InstallTask>(await File.ReadAllTextAsync(args[1], Encoding.UTF8)) ?? throw new InvalidDataException("更新任务无效");
                await UpdateProtocol.VerifyAsync(task.Package, task.Manifest, task.PublicKey);
                try { using var parent = Process.GetProcessById(task.ParentProcessId); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45)); await parent.WaitForExitAsync(timeout.Token); }
                catch (ArgumentException) { /* 原进程已退出。 */ }
                var start = new ProcessStartInfo(task.Package) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(task.Package) };
                start.ArgumentList.Add("/DIR=" + task.InstallDirectory.TrimEnd(Path.DirectorySeparatorChar));
                if (Process.Start(start) is null) throw new InvalidOperationException("安装程序未能启动");
                app.Shutdown();
            }
            catch (Exception ex) { text.Text = "更新安装失败：" + ex.Message + "\n请关闭此窗口并重新打开原程序后重试。"; }
        };
        window.Show();
        return true;
    }

    private static void CopyRuntime(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var path in Directory.EnumerateFiles(source)) File.Copy(path, Path.Combine(target, Path.GetFileName(path)), true);
        foreach (var directory in Directory.EnumerateDirectories(source)) CopyRuntime(directory, Path.Combine(target, Path.GetFileName(directory)));
    }

    private sealed record InstallTask(string Package, string InstallDirectory, int ParentProcessId, UpdateManifest Manifest, string PublicKey);
}
