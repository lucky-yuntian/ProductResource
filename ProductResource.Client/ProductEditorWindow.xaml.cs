using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ProductResource.Contracts;

namespace ProductResource.Client;

public partial class ProductEditorWindow : Window
{
 public List<string> ImagePaths { get; }=[];
 private readonly ObservableCollection<ImagePreview> _imagePreviews=[];
 private readonly List<(string Name,System.Windows.Controls.Control Control)> _customFields=[];
 public string ImageUrlValue=>ImageUrl.Text.Trim();
 public ProductEditorWindow(ProductDto? product,IEnumerable<DictionaryItemDto> brands,IEnumerable<ProductFieldDto>? fields=null){InitializeComponent();ImagePreviewList.ItemsSource=_imagePreviews;Brand.ItemsSource=brands.Where(x=>x.IsActive).Select(x=>x.Name).ToArray();foreach(var field in fields??[]){if(field.Type is "Brand" or "Category"||!field.IsActive)continue;var label=new System.Windows.Controls.TextBlock{Text=field.Name};System.Windows.Controls.Control control;if(field.Type=="Select"){var combo=new System.Windows.Controls.ComboBox{Padding=new Thickness(8),Margin=new Thickness(0,5,0,12),ItemsSource=field.Options.Where(x=>x.IsActive).Select(x=>x.Name).ToArray(),IsEditable=false};control=combo;}else control=new System.Windows.Controls.TextBox{Padding=new Thickness(8),Margin=new Thickness(0,5,0,12)};if(product?.CustomFields?.TryGetValue(field.Name,out var value)==true){if(control is System.Windows.Controls.ComboBox cb)cb.Text=value;else ((System.Windows.Controls.TextBox)control).Text=value;}_customFields.Add((field.Name,control));CustomFieldsPanel.Children.Add(label);CustomFieldsPanel.Children.Add(control);}if(product is not null){Sku.Text=product.Sku;ProductName.Text=product.Name;Brand.Text=product.Brand??"";Description.Text=product.Description;Oes.Text=string.Join(Environment.NewLine,product.OeNumbers);IsEnabledBox.IsChecked=product.IsActive;}}
 public ProductSaveRequest GetRequest()=>new(Sku.Text.Trim(),ProductName.Text.Trim(),Brand.Text.Trim(),null,Description.Text,Oes.Text.Split([';','；','\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),IsEnabledBox.IsChecked==true,_customFields.ToDictionary(x=>x.Name,x=>x.Control is System.Windows.Controls.ComboBox combo?combo.Text:((System.Windows.Controls.TextBox)x.Control).Text));
 private void AddImages_Click(object sender,RoutedEventArgs e){var d=new OpenFileDialog{Filter="产品图片|*.jpg;*.jpeg;*.png;*.webp",Multiselect=true};if(d.ShowDialog()!=true)return;foreach(var path in d.FileNames.Distinct(StringComparer.OrdinalIgnoreCase)){if(ImagePaths.Contains(path,StringComparer.OrdinalIgnoreCase))continue;try{var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=240;bitmap.UriSource=new Uri(Path.GetFullPath(path));bitmap.EndInit();bitmap.Freeze();ImagePaths.Add(path);_imagePreviews.Add(new ImagePreview(Path.GetFileName(path),bitmap));}catch(Exception ex){MessageBox.Show(this,$"无法预览图片“{Path.GetFileName(path)}”：{ex.Message}","图片读取失败",MessageBoxButton.OK,MessageBoxImage.Warning);}}ImagesLabel.Text=ImagePaths.Count==0?"尚未选择图片":$"已选择 {ImagePaths.Count} 张图片";}
 private sealed record ImagePreview(string FileName,BitmapImage Thumbnail);
 private void Save_Click(object sender,RoutedEventArgs e){if(string.IsNullOrWhiteSpace(Sku.Text)||string.IsNullOrWhiteSpace(ProductName.Text)){MessageBox.Show(this,"SKU 和产品名称不能为空。","资料不完整",MessageBoxButton.OK,MessageBoxImage.Information);return;}DialogResult=true;}
}
