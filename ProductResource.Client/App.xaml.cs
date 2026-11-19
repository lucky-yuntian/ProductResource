using System.Windows;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;
using ProductResource.Updates;

namespace ProductResource.Client;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (UpdateIntegration.TryRunInstaller(this, e.Args)) return;
        ApplyWindowsTheme();
        SystemEvents.UserPreferenceChanged += SystemThemeChanged;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= SystemThemeChanged;
        base.OnExit(e);
    }

    private void SystemThemeChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color)) return;
        Dispatcher.BeginInvoke(ApplyWindowsTheme);
    }

    private void ApplyWindowsTheme()
    {
        // 跟随 Windows 应用外观设置，在系统切换时同步更新 Material 色板。
        var useLightTheme = true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            useLightTheme = Convert.ToInt32(key?.GetValue("AppsUseLightTheme", 1)) != 0;
        }
        catch (UnauthorizedAccessException)
        {
            useLightTheme = true;
        }

        var bundledTheme = Resources.MergedDictionaries.OfType<BundledTheme>().FirstOrDefault();
        if (bundledTheme is not null) bundledTheme.BaseTheme = useLightTheme ? BaseTheme.Light : BaseTheme.Dark;
        SetAppBrushes(useLightTheme);
    }

    private void SetAppBrushes(bool useLightTheme)
    {
        var colors = useLightTheme
            ? new Dictionary<string, string>
            {
                ["App.Brush.Background"] = "#F4F7FC",
                ["App.Brush.Surface"] = "#FFFFFF",
                ["App.Brush.SurfaceVariant"] = "#EAF0F8",
                ["App.Brush.Primary"] = "#185ABC",
                ["App.Brush.OnPrimary"] = "#FFFFFF",
                ["App.Brush.Text"] = "#18283D",
                ["App.Brush.TextSecondary"] = "#52647A",
                ["App.Brush.Outline"] = "#AEBFD2",
                ["App.Brush.OutlineVariant"] = "#D8E2EE",
                ["App.Brush.Selection"] = "#DCEBFF",
                ["App.Brush.Navigation"] = "#17396C",
                ["App.Brush.NavigationRaised"] = "#1F4D91",
                ["App.Brush.NavigationActive"] = "#B9D4FF",
                ["App.Brush.OnNavigationActive"] = "#111820",
                ["App.Brush.OnNavigation"] = "#F4F8FF",
                ["App.Brush.NavigationMuted"] = "#B6C8E0",
                ["App.Brush.Error"] = "#B3261E",
                ["App.Brush.OnError"] = "#FFFFFF"
            }
            : new Dictionary<string, string>
            {
                ["App.Brush.Background"] = "#111820",
                ["App.Brush.Surface"] = "#1A2430",
                ["App.Brush.SurfaceVariant"] = "#273545",
                ["App.Brush.Primary"] = "#A8C7FA",
                ["App.Brush.OnPrimary"] = "#102B50",
                ["App.Brush.Text"] = "#E6EDF5",
                ["App.Brush.TextSecondary"] = "#B2C0D0",
                ["App.Brush.Outline"] = "#536579",
                ["App.Brush.OutlineVariant"] = "#35465A",
                ["App.Brush.Selection"] = "#273F5C",
                ["App.Brush.Navigation"] = "#0B1728",
                ["App.Brush.NavigationRaised"] = "#142A47",
                ["App.Brush.NavigationActive"] = "#B9D4FF",
                ["App.Brush.OnNavigationActive"] = "#111820",
                ["App.Brush.OnNavigation"] = "#EDF4FF",
                ["App.Brush.NavigationMuted"] = "#A5B8D0",
                ["App.Brush.Error"] = "#F2B8B5",
                ["App.Brush.OnError"] = "#601410"
            };

        foreach (var (key, value) in colors)
        {
            var color = (Color)ColorConverter.ConvertFromString(value);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Resources[key] = brush;
        }
    }
}
