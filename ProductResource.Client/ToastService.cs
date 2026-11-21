using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MaterialDesignThemes.Wpf;

namespace ProductResource.Client;

/// <summary>分级反馈级别。</summary>
public enum ToastLevel
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>Toast 上的可选操作。</summary>
public sealed record ToastAction(string Text, Action OnClick);

/// <summary>
/// 轻量级 Toast 反馈服务。宿主为界面右下角的 StackPanel，每条反馈以 Border 呈现，
/// 支持分级配色、自动消失、可选操作按钮与进度态。与状态栏 Status.Text 共存：
/// Status 承载常态信息（结果数、页码），Toast 承载关键操作反馈。
/// </summary>
public sealed class ToastService
{
    private readonly Panel _host;

    public ToastService(Panel host) => _host = host;

    public void Show(string message, ToastLevel level = ToastLevel.Info,
                     string? title = null, TimeSpan? duration = null,
                     ToastAction? action = null)
    {
        _host.Dispatcher.Invoke(() =>
        {
            var accent = ResolveBrush(level);
            var icon = ResolveIcon(level);

            var iconElement = new PackIcon
            {
                Kind = icon,
                Width = 18,
                Height = 18,
                Foreground = accent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            var textPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrWhiteSpace(title))
            {
                textPanel.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("App.Brush.Text")
                });
            }
            var messageBlock = new TextBlock
            {
                Text = message,
                FontSize = 13,
                Foreground = (Brush)FindResource("App.Brush.TextSecondary"),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 360,
                Margin = new Thickness(0, title is null ? 0 : 2, 0, 0)
            };
            textPanel.Children.Add(messageBlock);

            var content = new Grid { Margin = new Thickness(12, 10, 12, 10) };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(iconElement, 0);
            Grid.SetColumn(textPanel, 1);
            content.Children.Add(iconElement);
            content.Children.Add(textPanel);

            var closeButton = new Button
            {
                Content = new PackIcon { Kind = PackIconKind.Close, Width = 14, Height = 14 },
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "关闭",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            Grid.SetColumn(closeButton, 3);
            content.Children.Add(closeButton);

            var border = new Border
            {
                Background = (Brush)FindResource("App.Brush.Surface"),
                BorderBrush = (Brush)FindResource("App.Brush.OutlineVariant"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 10),
                SnapsToDevicePixels = true,
                MinWidth = 260,
                MaxWidth = 460
            };
            border.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 2,
                Opacity = 0.16,
                Color = Colors.Black
            };

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var stripe = new Border { Background = accent, CornerRadius = new CornerRadius(12, 0, 0, 12) };
            Grid.SetColumn(stripe, 0);
            Grid.SetColumn(content, 1);
            root.Children.Add(stripe);
            root.Children.Add(content);

            if (action is not null)
            {
                var actionButton = new Button
                {
                    Content = action.Text,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = accent,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                actionButton.Click += (_, _) =>
                {
                    try { action.OnClick(); } catch { /* 操作失败不应影响反馈关闭 */ }
                    Remove(border);
                };
                Grid.SetColumn(actionButton, 2);
                content.Children.Add(actionButton);
            }

            AutomationProperties.SetLiveSetting(border,
                level is ToastLevel.Error or ToastLevel.Warning ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);

            border.Child = root;
            _host.Children.Add(border);

            var timerDuration = duration ?? DefaultDuration(level, action is not null);
            if (timerDuration is not null)
            {
                var timer = new DispatcherTimer { Interval = timerDuration.Value };
                timer.Tick += (_, _) => { timer.Stop(); Remove(border); };
                timer.Start();
                border.Tag = timer;
            }

            closeButton.Click += (_, _) => Remove(border);
        });
    }

    public void Success(string message, TimeSpan? duration = null) => Show(message, ToastLevel.Success, "成功", duration);
    public void Info(string message) => Show(message, ToastLevel.Info);
    public void Warning(string message, ToastAction? action = null) => Show(message, ToastLevel.Warning, "提醒", action: action);
    public void Error(string message) => Show(message, ToastLevel.Error, "出错了");

    /// <summary>进度型反馈：返回一个 IDisposable，Dispose 时转为成功并自动消失。</summary>
    public IDisposable Progress(string message, string? doneText = null)
    {
        return new ProgressToast(this, message, doneText);
    }

    public void Clear()
    {
        _host.Dispatcher.Invoke(() =>
        {
            foreach (var child in _host.Children.OfType<Border>().ToArray()) Remove(child);
        });
    }

    private void Remove(Border border)
    {
        if (border.Tag is DispatcherTimer timer) timer.Stop();
        _host.Children.Remove(border);
    }

    private static TimeSpan? DefaultDuration(ToastLevel level, bool hasAction) => level switch
    {
        ToastLevel.Success => TimeSpan.FromSeconds(3),
        ToastLevel.Info => TimeSpan.FromSeconds(3),
        ToastLevel.Warning => hasAction ? null : TimeSpan.FromSeconds(6),
        ToastLevel.Error => null,
        _ => TimeSpan.FromSeconds(3)
    };

    private static Brush ResolveBrush(ToastLevel level) => (Brush)FindResource(level switch
    {
        ToastLevel.Success => "App.Brush.Success",
        ToastLevel.Warning => "App.Brush.Warning",
        ToastLevel.Error => "App.Brush.Error",
        _ => "App.Brush.Info"
    });

    private static PackIconKind ResolveIcon(ToastLevel level) => level switch
    {
        ToastLevel.Success => PackIconKind.CheckCircleOutline,
        ToastLevel.Warning => PackIconKind.AlertOutline,
        ToastLevel.Error => PackIconKind.CloseCircleOutline,
        _ => PackIconKind.InformationOutline
    };

    private static object FindResource(string key)
    {
        var app = Application.Current;
        return app is not null && app.Resources.Contains(key)
            ? app.Resources[key]
            : new SolidColorBrush(Colors.Transparent);
    }

    private sealed class ProgressToast : IDisposable
    {
        private readonly ToastService _owner;
        private readonly string _doneText;
        private bool _disposed;

        public ProgressToast(ToastService owner, string message, string? doneText)
        {
            _owner = owner;
            _doneText = doneText ?? message;
            _owner.Show(message, ToastLevel.Info, title: null, duration: null);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owner.Clear();
            _owner.Success(_doneText);
        }
    }
}
