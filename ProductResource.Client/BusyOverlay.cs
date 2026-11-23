using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProductResource.Client;

// 覆盖当前窗口并阻止重复输入，让远程操作的等待状态始终可见。
public sealed class BusyOverlay : Grid
{
    private readonly TextBlock _message;
    private readonly Border _panel;
    private readonly Dictionary<UIElement, bool> _disabledSiblings = [];
    private readonly DispatcherTimer _showTimer;
    private int _pending;

    public BusyOverlay()
    {
        Background = new SolidColorBrush(Color.FromArgb(150, 13, 24, 39));
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = true;
        _message = new TextBlock { Text = "正在处理…", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
        var progress = new ProgressBar { IsIndeterminate = true, Height = 4, MinWidth = 220 };
        var content = new StackPanel { MinWidth = 260 };
        content.Children.Add(_message);
        content.Children.Add(progress);
        _panel = new Border { Child = content, Padding = new Thickness(26, 22, 26, 24), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _panel.SetResourceReference(Border.BackgroundProperty, "App.Brush.Surface");
        _panel.SetResourceReference(Border.BorderBrushProperty, "App.Brush.Outline");
        _message.SetResourceReference(TextBlock.ForegroundProperty, "App.Brush.Text");
        Children.Add(_panel);
        _showTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _showTimer.Tick += (_, _) =>
        {
            _showTimer.Stop();
            if (_pending > 0) Visibility = Visibility.Visible;
        };
    }

    public IDisposable Begin(string message)
    {
        Dispatcher.VerifyAccess();
        _pending++;
        _message.Text = message;
        // 立即阻止鼠标和键盘重复提交，不能只用视觉遮挡覆盖按钮。
        if (_pending == 1 && Parent is Panel parent)
        {
            foreach (UIElement sibling in parent.Children)
            {
                if (ReferenceEquals(sibling, this)) continue;
                _disabledSiblings[sibling] = sibling.IsEnabled;
                sibling.SetCurrentValue(IsEnabledProperty, false);
            }
        }
        if (Visibility != Visibility.Visible && !_showTimer.IsEnabled) _showTimer.Start();
        return new Operation(this);
    }

    public void UpdateMessage(string message)
    {
        Dispatcher.VerifyAccess();
        _message.Text = message;
    }

    private void End()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(End); return; }
        _pending = Math.Max(0, _pending - 1);
        if (_pending == 0)
        {
            _showTimer.Stop();
            Visibility = Visibility.Collapsed;
            foreach (var sibling in _disabledSiblings)
                sibling.Key.SetCurrentValue(IsEnabledProperty, sibling.Value);
            _disabledSiblings.Clear();
        }
    }

    private sealed class Operation(BusyOverlay owner) : IDisposable
    {
        private BusyOverlay? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.End();
    }
}

// 网络断开时写请求结果可能未知，提示调用方刷新确认而不自动重试。
public sealed class BusyHttpHandler(BusyOverlay overlay) : DelegatingHandler(new HttpClientHandler())
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method == HttpMethod.Get || request.Method == HttpMethod.Head || request.Method == HttpMethod.Options)
            return await base.SendAsync(request, cancellationToken);

        using var operation = overlay.Begin("正在向服务端提交更改…");
        HttpResponseMessage? received = null;
        try
        {
            received = await base.SendAsync(request, cancellationToken);
            // 响应正文读完才结束遮罩，避免慢网络下只收到响应头就恢复操作。
            await received.Content.LoadIntoBufferAsync(cancellationToken);
            return received;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException)
        {
            received?.Dispose();
            var response = new HttpResponseMessage((HttpStatusCode)599)
            {
                RequestMessage = request,
                Content = new StringContent("网络中断，服务端可能已处理此操作。请刷新确认结果后再重试。详情：" + ex.Message, Encoding.UTF8, "text/plain")
            };
            response.Headers.TryAddWithoutValidation("X-Operation-Outcome", "unknown");
            return response;
        }
    }
}
