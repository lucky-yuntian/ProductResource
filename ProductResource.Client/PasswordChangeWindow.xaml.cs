using System.Windows;
using MessageBox = ProductResource.Client.ThemedMessageBox;

namespace ProductResource.Client;

public partial class PasswordChangeWindow : Window
{
    public string Current => CurrentPassword.Password;
    public string Next => NewPassword.Password;

    public PasswordChangeWindow()
    {
        InitializeComponent();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Next.Length < 10)
        {
            MessageBox.Show(this, "新密码至少 10 位。", "密码不符合要求", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }
}
