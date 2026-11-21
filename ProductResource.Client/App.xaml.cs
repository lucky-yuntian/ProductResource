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
                ["App.Brush.NavigationMuted"] = "#D6E4F7",
                ["App.Brush.Error"] = "#B3261E",
                ["App.Brush.OnError"] = "#FFFFFF",
                ["App.Brush.Blue50"] = "#EAF1FB",
                ["App.Brush.Blue100"] = "#BBD3F5",
                ["App.Brush.Blue300"] = "#6E9FEA",
                ["App.Brush.Blue500"] = "#185ABC",
                ["App.Brush.Blue700"] = "#123F85",
                ["App.Brush.Blue900"] = "#0B2A5B",
                ["App.Brush.Success"] = "#2E7D5B",
                ["App.Brush.OnSuccess"] = "#FFFFFF",
                ["App.Brush.Warning"] = "#B26A00",
                ["App.Brush.OnWarning"] = "#FFFFFF",
                ["App.Brush.Info"] = "#185ABC",
                ["App.Brush.OeText"] = "#8A6D3B",
                ["App.Brush.OeSurface"] = "#FBF6EA",
                ["App.Brush.OeBorder"] = "#E7D9B4",
                ["App.Brush.TextHint"] = "#7C8CA0",
                ["App.Brush.FuzzyOn"] = "#173B70",
                ["App.Brush.FuzzyOff"] = "#546074",
                ["App.Brush.FuzzyHover"] = "#14FFFFFF",
                ["App.Brush.FuzzyThumbInk"] = "#173B70"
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
                ["App.Brush.NavigationMuted"] = "#C7D8EE",
                ["App.Brush.Error"] = "#F2B8B5",
                ["App.Brush.OnError"] = "#601410",
                ["App.Brush.Blue50"] = "#12233B",
                ["App.Brush.Blue100"] = "#1A3355",
                ["App.Brush.Blue300"] = "#4E79B5",
                ["App.Brush.Blue500"] = "#A8C7FA",
                ["App.Brush.Blue700"] = "#C7DCFF",
                ["App.Brush.Blue900"] = "#E6EEFF",
                ["App.Brush.Success"] = "#5DD39E",
                ["App.Brush.OnSuccess"] = "#102B20",
                ["App.Brush.Warning"] = "#FFB454",
                ["App.Brush.OnWarning"] = "#3A2600",
                ["App.Brush.Info"] = "#A8C7FA",
                ["App.Brush.OeText"] = "#E0C589",
                ["App.Brush.OeSurface"] = "#2A261C",
                ["App.Brush.OeBorder"] = "#4A3F26",
                ["App.Brush.TextHint"] = "#93A4B8",
                ["App.Brush.FuzzyOn"] = "#0B2A5B",
                ["App.Brush.FuzzyOff"] = "#3C4A5C",
                ["App.Brush.FuzzyHover"] = "#1AFFFFFF",
                ["App.Brush.FuzzyThumbInk"] = "#0B2A5B"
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
