using System.Windows;
using System.Windows.Controls;

namespace ProductResource.Client;

public partial class PasswordChangeWindow : Window
{
    private readonly ToastService _toast;

    public string Current => CurrentPassword.Password;
    public string Next => NewPassword.Password;

    public PasswordChangeWindow()
    {
        InitializeComponent();
        _toast = new ToastService(ToastHost);
        NewPassword.PasswordChanged += (_, _) => UpdateStrength();
    }

    private void UpdateStrength()
    {
        var value = NewPassword.Password;
        var (label, brush) = value.Length switch
        {
            0 => ("密码强度：—", "App.Brush.TextHint"),
            < 10 => ("密码强度：不足 10 位", "App.Brush.Error"),
            < 14 => ("密码强度：合格", "App.Brush.Success"),
            _ => ("密码强度：强", "App.Brush.Success")
        };
        PasswordStrength.Text = label;
        PasswordStrength.SetResourceReference(TextBlock.ForegroundProperty, brush);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Next.Length < 10)
        {
            _toast.Show("新密码至少需要 10 位，请重新输入。", ToastLevel.Warning, "密码不符合要求");
            return;
        }

        DialogResult = true;
    }
}
