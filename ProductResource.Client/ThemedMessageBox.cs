using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace ProductResource.Client;

/// <summary>
/// 提供与客户端主题一致的提示和确认窗口。
/// </summary>
public static class ThemedMessageBox
{
    public static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var confirm = buttons == MessageBoxButton.YesNo;
        var window = new Window
        {
            Title = title,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            MinHeight = 210,
            MaxHeight = 520
        };
        WindowChrome.SetWindowChrome(window, (WindowChrome)Application.Current.FindResource("AppWindowChrome"));

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            BorderBrush = Brush(window, "App.Brush.Outline"),
            Background = Brush(window, "App.Brush.Background"),
            Child = root
        };
        window.Content = frame;
        root.Children.Add(new ChromeTitleBar());

        var body = new DockPanel { Margin = new Thickness(26, 24, 26, 18), LastChildFill = true };
        var icon = new TextBlock
        {
            Text = image == MessageBoxImage.Error ? "×" : image == MessageBoxImage.Warning ? "!" : "i",
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            Foreground = Brush(window, image == MessageBoxImage.Error ? "App.Brush.Error" : "App.Brush.Primary"),
            Width = 36,
            VerticalAlignment = VerticalAlignment.Top,
            TextAlignment = TextAlignment.Center
        };
        DockPanel.SetDock(icon, Dock.Left);
        body.Children.Add(icon);
        body.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 280,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush(window, "App.Brush.Text")
        });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(24, 0, 24, 20)
        };
        if (confirm)
        {
            var cancel = Button(window, "取消", "TonalButton");
            cancel.IsCancel = true;
            cancel.Click += (_, _) => window.DialogResult = false;
            actions.Children.Add(cancel);
        }
        var accept = Button(window, confirm ? "是" : "确定", "PrimaryButton");
        accept.IsDefault = true;
        accept.Click += (_, _) => window.DialogResult = true;
        actions.Children.Add(accept);
        Grid.SetRow(actions, 2);
        root.Children.Add(actions);

        window.ShowDialog();
        return confirm
            ? window.DialogResult == true ? MessageBoxResult.Yes : MessageBoxResult.No
            : MessageBoxResult.OK;
    }

    private static Button Button(Window window, string text, string styleKey) => new()
    {
        Content = text,
        MinWidth = 96,
        Margin = new Thickness(8, 0, 0, 0),
        Style = (Style)window.FindResource(styleKey)
    };

    private static Brush Brush(FrameworkElement element, string key) => (Brush)element.FindResource(key);
}
