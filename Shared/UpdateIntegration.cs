using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
                if (ShowPrompt(owner, "检查测试版", "当前无可用正式版更新，是否检查测试版？", "检查测试版", "取消"))
                    manifest = await protocol.CheckAsync(appId, currentVersion, "test");
                else return;
            }
            if (manifest is null) { if (manual) ShowNotice(owner, "检查更新", "当前无可用更新。"); return; }
            var prompt = $"发现版本 {manifest.Version}（当前 {currentVersion}）\n{manifest.ReleaseNotes}\n\n下载完成并校验后将退出本程序，启动安装程序。";
            if (manifest.Mandatory) ShowNotice(owner, "必须更新", prompt + "\n此更新为必需更新。");
            else if (!ShowPrompt(owner, "发现新版本", prompt + "\n是否继续？", "立即更新", "稍后提醒")) return;

            var status = new TextBlock { Text = "正在下载更新包…", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) };
            progress = CreateUpdateWindow(owner, "程序更新", status, 440, 170);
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
                var installDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
                var start = new ProcessStartInfo(package)
                {
                    UseShellExecute = true,
                    WorkingDirectory = work,
                    Arguments = $"/DIR=\"{installDirectory}\""
                };
                _ = Process.Start(start) ?? throw new InvalidOperationException("Windows 未能启动更新安装程序");
            }
            catch { try { File.Delete(package); } catch { } throw; }
            progress.Close(); progress = null;
            await Task.Delay(700);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException) { if (manual) ShowNotice(owner, "程序更新", "更新已取消或连接超时，可再次检查更新。"); }
        catch (Exception ex)
        {
            // 自动检查失败只写日志，不打断登录和服务启动。
            if (manual || progress is not null) ShowNotice(owner, "更新失败", ex.Message);
            Trace.WriteLine("更新失败：" + ex);
        }
        finally { progress?.Close(); _busy = false; }
    }

    public static bool TryRunInstaller(Application app, string[] args)
    {
        if (args.Length != 2 || args[0] != ApplyArgument) return false;
        app.StartupUri = null;
        var text = new TextBlock { Text = "正在等待原程序退出…", TextWrapping = TextWrapping.Wrap, Foreground = Brush("#18283D"), FontSize = 14 };
        var window = CreateUpdateWindow(null, "正在准备安装", text, 480, 190);
        window.Loaded += async (_, _) =>
        {
            try
            {
                var task = JsonSerializer.Deserialize<InstallTask>(await File.ReadAllTextAsync(args[1], Encoding.UTF8)) ?? throw new InvalidDataException("更新任务无效");
                await UpdateProtocol.VerifyAsync(task.Package, task.Manifest, task.PublicKey);
                try { using var parent = Process.GetProcessById(task.ParentProcessId); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45)); await parent.WaitForExitAsync(timeout.Token); }
                catch (ArgumentException) { /* 原进程已退出。 */ }
                var installDirectory = Path.TrimEndingDirectorySeparator(task.InstallDirectory);
                // 由安装包自身触发 UAC，安装目录以带引号的命令行参数传递。
                var start = new ProcessStartInfo(task.Package)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(task.Package),
                    Arguments = $"/DIR=\"{installDirectory}\""
                };
                if (!File.Exists(task.Package)) throw new FileNotFoundException("下载后的安装程序不存在。", task.Package);
                _ = Process.Start(start) ?? throw new InvalidOperationException("安装程序未能启动");
                text.Text = "安装程序已启动，正在切换到安装向导…";
                await Task.Delay(500);
                app.Shutdown();
            }
            catch (Exception ex)
            {
                text.Text = "更新安装失败：" + ex.Message + "\n请关闭此窗口并重新打开原程序后重试。";
                window.Title = "安装未启动";
            }
        };
        window.Show();
        return true;
    }

    private static Window CreateUpdateWindow(Window? owner, string title, UIElement content, double width, double height)
    {
        var panel = new Border
        {
            Background = Brush("#FFFFFF"),
            BorderBrush = Brush("#D8E2EE"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(24),
            Child = content
        };
        return new Window
        {
            Owner = owner,
            Title = title,
            Width = width,
            Height = height,
            MinWidth = width,
            MinHeight = height,
            SizeToContent = SizeToContent.Height,
            Background = Brush("#F4F7FC"),
            Foreground = Brush("#18283D"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Content = panel
        };
    }

    private static bool ShowPrompt(Window owner, string title, string message, string accept, string cancel)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#18283D"), Margin = new Thickness(0, 0, 0, 12) });
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#52647A"), Margin = new Thickness(0, 0, 0, 22) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelButton = CreateDialogButton(cancel, false);
        cancelButton.Margin = new Thickness(0, 0, 8, 0);
        cancelButton.Click += (_, _) => ((Window)content.Tag!).DialogResult = false;
        var acceptButton = CreateDialogButton(accept, true);
        acceptButton.Click += (_, _) => ((Window)content.Tag!).DialogResult = true;
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(acceptButton);
        content.Children.Add(buttons);
        var window = CreateUpdateWindow(owner, "程序更新", content, 500, 260);
        content.Tag = window;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        return window.ShowDialog() == true;
    }

    private static void ShowNotice(Window owner, string title, string message)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#18283D"), Margin = new Thickness(0, 0, 0, 12) });
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#52647A"), Margin = new Thickness(0, 0, 0, 20) });
        var button = CreateDialogButton("知道了", true);
        button.HorizontalAlignment = HorizontalAlignment.Right;
        button.Click += (_, _) => ((Window)content.Tag!).Close();
        content.Children.Add(button);
        var window = CreateUpdateWindow(owner, "程序更新", content, 500, 250);
        content.Tag = window;
        window.ShowInTaskbar = false;
        window.ShowDialog();
    }

    private static Button CreateDialogButton(string text, bool primary) => new()
    {
        Content = text,
        MinWidth = 96,
        MinHeight = 38,
        Padding = new Thickness(14, 7, 14, 7),
        Background = Brush(primary ? "#185ABC" : "#EAF0F8"),
        Foreground = Brush(primary ? "#FFFFFF" : "#18283D"),
        BorderBrush = Brush(primary ? "#185ABC" : "#D8E2EE"),
        BorderThickness = new Thickness(1),
        Cursor = System.Windows.Input.Cursors.Hand
    };

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    private sealed record InstallTask(string Package, string InstallDirectory, int ParentProcessId, UpdateManifest Manifest, string PublicKey);
}
