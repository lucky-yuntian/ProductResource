using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ProductResource.Contracts;
using MessageBox = ProductResource.Client.ThemedMessageBox;

namespace ProductResource.Client;

public partial class ProductEditorWindow : Window
{
 public List<long> DeletedImageIds { get; }=[];
 public List<string> ImagePaths { get; }=[];
 private readonly ObservableCollection<ImagePreview> _imagePreviews=[];
 private readonly List<(ProductFieldDto Field,System.Windows.Controls.Control Control)> _fields=[];
 private readonly List<(long FieldId,System.Windows.Controls.CheckBox CheckBox)> _milestoneFields=[];
 private readonly bool _developmentMode;
 private readonly ToastService _toast;
 public string ImageUrlValue=>ImageUrl.Text.Trim();

 public ProductEditorWindow(ProductDto? product,IEnumerable<DictionaryItemDto> brands,IEnumerable<ProductFieldDto>? fields=null,bool developmentMode=false,string developmentSkuLabel="SKU")
 {
  InitializeComponent();_toast=new ToastService(ToastHost);_developmentMode=developmentMode;ImagePreviewList.ItemsSource=_imagePreviews;
  if(product is not null){var stamp=product.UpdatedAtUtc!=default?product.UpdatedAtUtc:product.CreatedAtUtc;LastModifiedText.Text=stamp!=default?$"上次修改：{stamp.ToLocalTime():yyyy-MM-dd HH:mm}"+(string.IsNullOrWhiteSpace(product.UpdatedByUsername)?"":$" · {product.UpdatedByUsername}"):"";}if(_developmentMode){Title="开发档案";EditorHeading.Text="开发档案";DevelopmentSkuPanel.Visibility=Visibility.Visible;DevelopmentSkuLabel.Text=string.IsNullOrWhiteSpace(developmentSkuLabel)?"SKU":developmentSkuLabel;DevelopmentMilestonePanel.Visibility=Visibility.Visible;DevelopmentSku.Text=product?.Sku??"";OeInputPanel.Visibility=Visibility.Collapsed;CustomerInputPanel.Visibility=Visibility.Collapsed;}
  foreach(var field in fields??[])
  {
   if(!field.IsActive)continue;
   if(_developmentMode&&field.Type=="Milestone")
   {
    var check=new System.Windows.Controls.CheckBox{Content=field.Name,Tag=field.Id,IsChecked=product?.SelectedMilestoneFieldIds?.Contains(field.Id)==true,Margin=new Thickness(0,3,14,3)};
    MilestoneFieldsPanel.Children.Add(check);_milestoneFields.Add((field.Id,check));continue;
   }
   if(field.Type=="Milestone")continue;
   var label=new System.Windows.Controls.TextBlock{Text=field.Name,FontWeight=FontWeights.Medium,Margin=new Thickness(0,0,0,5)};
   if(field.SystemKey=="sku"){var star=new System.Windows.Documents.Run{Text=" *",Foreground=(System.Windows.Media.Brush)FindResource("App.Brush.Error")};label.Inlines.Add(star);}
   System.Windows.Controls.Control control;
   if(field.Type=="Select")control=new System.Windows.Controls.ComboBox{Padding=new Thickness(8),ItemsSource=field.Options.Where(x=>x.IsActive).Select(x=>x.Name).ToArray(),IsEditable=false};
   else control=new System.Windows.Controls.TextBox{Padding=new Thickness(8)};
   var existing=product?.FieldValuesById?.GetValueOrDefault(field.Id.ToString());
   if(existing is null&&product is not null)existing=field.SystemKey switch{"sku"=>product.Sku,"name"=>product.Name,"brand"=>product.Brand,"description"=>product.Description,_=>null};
   if(control is System.Windows.Controls.ComboBox combo)combo.SelectedItem=existing;
   else ((System.Windows.Controls.TextBox)control).Text=existing??"";
   var card=new System.Windows.Controls.Border{Margin=new Thickness(0,0,12,12),Padding=new Thickness(10),BorderBrush=(System.Windows.Media.Brush)FindResource("App.Brush.OutlineVariant"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Background=(System.Windows.Media.Brush)FindResource("App.Brush.Surface")};
   var content=new System.Windows.Controls.StackPanel();content.Children.Add(label);content.Children.Add(control);card.Child=content;CustomFieldsPanel.Children.Add(card);_fields.Add((field,control));
  }
  if(product is not null){Oes.Text=string.Join(Environment.NewLine,product.OeNumbers);CustomerNumbers.Text=string.Join(Environment.NewLine,product.CustomerNumbers??[]);IsEnabledBox.IsChecked=product.IsActive;}
 }

 public ProductSaveRequest GetRequest()
 {
  var values=_fields.ToDictionary(x=>x.Field.Id.ToString(),x=>x.Control is System.Windows.Controls.ComboBox combo?combo.SelectedItem?.ToString()??"":((System.Windows.Controls.TextBox)x.Control).Text);
  string Value(string key)=>_fields.FirstOrDefault(x=>x.Field.SystemKey==key) is var item&&item.Field is not null?item.Control is System.Windows.Controls.ComboBox combo?combo.SelectedItem?.ToString()??"":((System.Windows.Controls.TextBox)item.Control).Text:"";
  return new ProductSaveRequest(Value("sku"),Value("name"),Value("brand"),null,Value("description"),SplitNumbers(Oes.Text),IsEnabledBox.IsChecked==true,null,values,SplitNumbers(CustomerNumbers.Text));
 }

 public DevelopmentRecordSaveRequest GetDevelopmentRequest()
 {
  var values=_fields.ToDictionary(x=>x.Field.Id.ToString(),x=>x.Control is System.Windows.Controls.ComboBox combo?combo.SelectedItem?.ToString()??"":((System.Windows.Controls.TextBox)x.Control).Text);
  var skuValue=DevelopmentSku.Text.Trim();
  return new DevelopmentRecordSaveRequest(skuValue,IsEnabledBox.IsChecked==true,values,_milestoneFields.Where(item=>item.CheckBox.IsChecked==true).Select(item=>item.FieldId).ToArray());
 }

 private static string[] SplitNumbers(string text)=>text.Split([';','；','/','\\','\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 private void AddImages_Click(object sender,RoutedEventArgs e){var d=new OpenFileDialog{Filter="产品图片|*.jpg;*.jpeg;*.png;*.webp",Multiselect=true};if(d.ShowDialog()!=true)return;foreach(var path in d.FileNames.Distinct(StringComparer.OrdinalIgnoreCase)){if(ImagePaths.Contains(path,StringComparer.OrdinalIgnoreCase))continue;try{var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=240;bitmap.UriSource=new Uri(Path.GetFullPath(path));bitmap.EndInit();bitmap.Freeze();ImagePaths.Add(path);_imagePreviews.Add(new ImagePreview(Path.GetFileName(path),bitmap,LocalPath:path));}catch(Exception ex){_toast.Warning($"无法预览图片“{Path.GetFileName(path)}”：{ex.Message}");}}UpdateImagesLabel();}
 // 使用与主界面相同的已认证 HTTP 客户端读取 NAS/URL 图片。
 public async Task LoadExistingImagesAsync(ProductDto? product,System.Net.Http.HttpClient http)
 {
  if(product is null)return;
  foreach(var image in product.Images.OrderByDescending(x=>x.IsPrimary).ThenBy(x=>x.SortOrder))
  {
   BitmapImage? bitmap=null;var label=image.OriginalName??"产品图片";
   try{var route=image.SourceType=="Development"?"api/development/images":"api/images";var bytes=await http.GetByteArrayAsync($"{route}/{image.Id}");using var stream=new MemoryStream(bytes);bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=240;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();}
   catch(Exception ex){label+="（预览失败）";ImagesLabel.ToolTip=ex.Message;}
   _imagePreviews.Add(new ImagePreview(label,bitmap,image.Id));
  }
  UpdateImagesLabel();
 }
 private void RemoveImage_Click(object sender,RoutedEventArgs e)
 {
  if(sender is not FrameworkElement{DataContext:ImagePreview image})return;
  if(image.Id is long id)DeletedImageIds.Add(id);else if(image.LocalPath is not null)ImagePaths.Remove(image.LocalPath);
  _imagePreviews.Remove(image);UpdateImagesLabel();
 }
 private void UpdateImagesLabel()=>ImagesLabel.Text=$"保留 {_imagePreviews.Count} 张图片，待删除 {DeletedImageIds.Count} 张（保存后生效）";
 private sealed record ImagePreview(string FileName,BitmapImage? Thumbnail,long? Id=null,string? LocalPath=null);

 private void Save_Click(object sender,RoutedEventArgs e){var sku=_fields.FirstOrDefault(x=>x.Field.SystemKey=="sku");var skuValue=sku.Field is null?"":sku.Control is System.Windows.Controls.ComboBox cb?cb.SelectedItem?.ToString()??"":((System.Windows.Controls.TextBox)sku.Control).Text;if(!_developmentMode&&string.IsNullOrWhiteSpace(skuValue)){_toast.Warning("SKU 不能为空");return;}DialogResult=true;}
}
