using System.Windows;
using Microsoft.Win32;
using ProductResource.Contracts;

namespace ProductResource.Client;

public partial class ProductEditorWindow : Window
{
 public List<string> ImagePaths { get; }=[];
 public string ImageUrlValue=>ImageUrl.Text.Trim();
 public ProductEditorWindow(ProductDto? product,IEnumerable<DictionaryItemDto> brands,IEnumerable<DictionaryItemDto> categories){InitializeComponent();Brand.ItemsSource=brands.Select(x=>x.Name).ToArray();Category.ItemsSource=categories.Select(x=>x.Name).ToArray();if(product is not null){Sku.Text=product.Sku;ProductName.Text=product.Name;Brand.Text=product.Brand??"";Category.Text=product.Category??"";Description.Text=product.Description;Oes.Text=string.Join(Environment.NewLine,product.OeNumbers);IsEnabledBox.IsChecked=product.IsActive;}}
 public ProductSaveRequest GetRequest()=>new(Sku.Text.Trim(),ProductName.Text.Trim(),Brand.Text.Trim(),Category.Text.Trim(),Description.Text,Oes.Text.Split([';','；','\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),IsEnabledBox.IsChecked==true);
 private void AddImages_Click(object sender,RoutedEventArgs e){var d=new OpenFileDialog{Filter="产品图片|*.jpg;*.jpeg;*.png;*.webp",Multiselect=true};if(d.ShowDialog()==true){ImagePaths.AddRange(d.FileNames);ImagesLabel.Text=$"已选择 {ImagePaths.Count} 张图片";}}
 private void Save_Click(object sender,RoutedEventArgs e){if(string.IsNullOrWhiteSpace(Sku.Text)||string.IsNullOrWhiteSpace(ProductName.Text)){MessageBox.Show(this,"SKU 和产品名称不能为空。","资料不完整",MessageBoxButton.OK,MessageBoxImage.Information);return;}DialogResult=true;}
}
