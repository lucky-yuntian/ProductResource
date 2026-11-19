using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ProductResource.Client;

public partial class ChromeTitleBar : UserControl
{
    public ChromeTitleBar()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var window = Window.GetWindow(this);
            if (window is null) return;
            MaximizeButton.Visibility = window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip
                ? Visibility.Visible
                : Visibility.Collapsed;
            MinimizeButton.Visibility = window.ResizeMode is ResizeMode.NoResize
                ? Visibility.Collapsed
                : Visibility.Visible;
            window.StateChanged += (_, _) => UpdateMaximizeState(window);
            UpdateMaximizeState(window);
        };
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var window = Window.GetWindow(this);
        if (window is null || e.OriginalSource is DependencyObject source && FindButton(source) is not null) return;
        // 自绘标题栏仍保留系统窗口的拖动与双击最大化操作。
        if (e.ClickCount == 2 && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        if (e.LeftButton == MouseButtonState.Pressed) window.DragMove();
    }

    private static Button? FindButton(DependencyObject source)
    {
        while (source is not null)
        {
            if (source is Button button) return button;
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }
        return null;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window) window.WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window)
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateMaximizeState(Window window)
    {
        var maximized = window.WindowState == WindowState.Maximized;
        MaximizeIcon.Kind = maximized
            ? MaterialDesignThemes.Wpf.PackIconKind.WindowRestore
            : MaterialDesignThemes.Wpf.PackIconKind.WindowMaximize;
        MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
