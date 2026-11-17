using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ProductResource.Client;

public partial class ImageZoomWindow : Window
{
    public ImageZoomWindow(ImageSource source)
    {
        InitializeComponent();
        ZoomImage.Source = source;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
