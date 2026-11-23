using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ProductResource.Contracts;
using ProductResource.Updates;
using MessageBox = ProductResource.Client.ThemedMessageBox;

namespace ProductResource.Client;

public partial class MainWindow : Window
{
 private Dictionary<string,double> _columnWidths=[];
 private bool _batchSettingsLoading;
 private System.Threading.CancellationTokenSource? _batchSettingsSaveDelay;
 private bool _fuzzyMatchEnabled;
 private int _fuzzyMatchThreshold=95;
 private readonly BusyOverlay _busyOverlay;
 private readonly ToastService _toast;
 private System.Windows.Controls.Primitives.Popup _moreActionsPopup=null!;
 private readonly Dictionary<System.Windows.Controls.DataGridColumn,string> _columnKeys=[];
 private Dictionary<System.Windows.Controls.DataGridColumn,double> _columnWidthsBeforeResize=[];
 private readonly System.Threading.SemaphoreSlim _widthSaveLock=new(1,1);
 private HttpClient _http=new(); private readonly ClientImageCache _imageCache=new(); private string _token=""; private string _role=""; private string _username=""; private bool _isAdministrator; private bool _isRootAdmin; private bool _selectedDevelopmentSkuNode; private string[] _permissions=["productSearch.view"]; private int _page=1; private int _lastLoadedPage=1; private int _searchPageSize=20; private int _archivePageSize=20; private bool _archiveMode; private bool _developmentMode; private bool _developmentCategoryMode; private bool _listSettingsDevelopment; private bool _loadingPageSizes; private bool _loadingRoleTargets; private bool _loadingNumberPageSize; private bool _loadingSearchFields; private readonly System.Threading.SemaphoreSlim _searchFieldsSaveLock=new(1,1); private int _numberPage=1; private int _lastLoadedNumberPage=1; private int _numberPageSize=20; private long? _selectedTask; private ProductListSettingsDto? _columnSettings; private ProductFieldDto[] _detailFieldDefinitions=[]; private ProductFieldDto? _selectedField; private RoleDto[] _roles=[]; private UserDto[] _users=[]; private System.Windows.Point _dragStart; private System.Windows.Controls.Border? _dragColumn; private readonly Dictionary<string,System.Windows.Controls.CheckBox> _permissionChecks=new(StringComparer.Ordinal); private readonly Dictionary<string,System.Windows.Controls.CheckBox> _searchFieldChecks=new(StringComparer.Ordinal); private readonly System.Windows.Controls.StackPanel _listColumnChoices=new(); private readonly System.Windows.Controls.TreeView _fieldTree=new(); private readonly System.Windows.Controls.TreeView _permissionTreeControl=new(); private readonly System.Windows.Controls.TextBox _editFieldName=new(){Width=220,Padding=new Thickness(7)}; private readonly System.Windows.Controls.CheckBox _editFieldActive=new(){Content="启用字段",IsChecked=true,Margin=new Thickness(8,0,8,0)}; private System.Windows.Controls.Panel _fieldEditPanel=null!; private System.Windows.Controls.Button _addOptionButton=null!; private readonly System.Windows.Controls.TextBox _newFieldName=new(){Width=160,Height=44,MinHeight=44,Padding=new Thickness(7),Margin=new Thickness(0,0,8,0)}; private readonly System.Windows.Controls.ComboBox _newFieldType=new(){Width=130,Height=44,MinHeight=44,Margin=new Thickness(0,0,8,0)}; private readonly string _settingsPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProductResource","client.json");
 private System.Windows.Controls.Button _archiveAddButton=null!; private System.Windows.Controls.Button _archiveEditButton=null!; private System.Windows.Controls.Button _archiveDeleteButton=null!; private System.Windows.Controls.Button _archiveImportButton=null!; private System.Windows.Controls.Button _archiveRefreshButton=null!; private System.Windows.Controls.Button _columnsButton=null!; private System.Windows.Controls.Button _deleteFieldButton=null!;
 private readonly System.Windows.Controls.StackPanel _milestoneStagePanel=new(); private readonly System.Windows.Controls.StackPanel _milestoneStageRows=new(); private readonly System.Windows.Controls.TextBox _newMilestoneStageName=new(){Width=240,Padding=new Thickness(7),Margin=new Thickness(0,0,8,0)}; private System.Windows.Controls.Border _milestoneStageCard=null!;
 private string _developmentSkuLabel="SKU";
 private int _operationLogsPage=1;private int _operationLogsPageSize=50;private int _operationLogsTotal;
 private IReadOnlyList<DetailFieldRow> _currentDetailAttributes=[]; private string _currentDetailSearchTerm="";

  public MainWindow(){InitializeComponent();_toast=new ToastService(ToastHost);FuzzyThresholdPopup.PlacementTarget=FuzzyThresholdButton;FuzzyThresholdPopup.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;var original=(UIElement)Content;Content=null;var windowRoot=new System.Windows.Controls.Grid();windowRoot.Children.Add(original);_busyOverlay=new BusyOverlay();windowRoot.Children.Add(_busyOverlay);Content=windowRoot;UpdateIntegration.Attach(this,UpdateProtocol.ClientId);SetupAdminControls();SetupFieldControls();SetupProductViewControls();SetupListSettingsControls();LoadClientSettings();if(string.IsNullOrWhiteSpace(ApiUrl.Text))ApiUrl.Text="http://localhost:8000";ProductsGrid.AddHandler(System.Windows.Input.Mouse.PreviewMouseDownEvent,new System.Windows.Input.MouseButtonEventHandler(ProductColumns_MouseDown),true);ProductsGrid.AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent,new System.Windows.Input.MouseButtonEventHandler(ProductColumns_MouseUp),true);RememberPassword.Unchecked+=RememberPassword_Unchecked;}
 private async void CheckUpdate_Click(object sender,RoutedEventArgs e)=>await UpdateIntegration.CheckAsync(this,UpdateProtocol.ClientId,true);

  private void SetupAdminControls(){UsersGrid.Columns.Clear();var headerStyle=(Style)FindResource("GridColumnHeader");var cellStyle=(Style)FindResource("GridCellText");var codeStyle=(Style)FindResource("GridCellCode");
  UsersGrid.Columns.Add(new System.Windows.Controls.DataGridTextColumn{Header="用户编码",Binding=new System.Windows.Data.Binding(nameof(UserDto.Username)),Width=new System.Windows.Controls.DataGridLength(1,System.Windows.Controls.DataGridLengthUnitType.Star),MinWidth=110,HeaderStyle=headerStyle,ElementStyle=codeStyle});
  UsersGrid.Columns.Add(new System.Windows.Controls.DataGridTextColumn{Header="显示名称",Binding=new System.Windows.Data.Binding(nameof(UserDto.DisplayName)),Width=new System.Windows.Controls.DataGridLength(1.5,System.Windows.Controls.DataGridLengthUnitType.Star),MinWidth=110,HeaderStyle=headerStyle,ElementStyle=cellStyle});
  UsersGrid.Columns.Add(new System.Windows.Controls.DataGridTextColumn{Header="角色",Binding=new System.Windows.Data.Binding(nameof(UserDto.RoleDisplay)),Width=new System.Windows.Controls.DataGridLength(1,System.Windows.Controls.DataGridLengthUnitType.Star),MinWidth=100,HeaderStyle=headerStyle,ElementStyle=cellStyle});
  UsersGrid.Columns.Add(new System.Windows.Controls.DataGridTemplateColumn{Header="状态",Width=new System.Windows.Controls.DataGridLength(1,System.Windows.Controls.DataGridLengthUnitType.Star),MinWidth=100,HeaderStyle=headerStyle,CellTemplate=(System.Windows.DataTemplate)FindResource("ActiveStatusBadge")});
  _permissionChecks.Clear();PermissionTree.Items.Clear();
  System.Windows.Controls.TreeViewItem AddModule(string key,string label,params (string Action,string ActionLabel)[] actions)
  {
   var module=new System.Windows.Controls.TreeViewItem{Header=label,IsExpanded=false,Tag=key,Margin=new Thickness(0,2,0,2),Padding=new Thickness(2)};
   foreach(var (action,actionLabel) in actions){var permission=$"{key}.{action}";var check=new System.Windows.Controls.CheckBox{Content=actionLabel,Tag=permission,Margin=new Thickness(4,0,8,0),MinHeight=26,FontSize=14};_permissionChecks[permission]=check;module.Items.Add(new System.Windows.Controls.TreeViewItem{Header=check,IsExpanded=false,Margin=new Thickness(0,0,0,1),Padding=new Thickness(2)});}
   return module;
  }
  System.Windows.Controls.TreeViewItem AddGroup(string key,string label,params System.Windows.Controls.TreeViewItem[] modules)
  {var group=new System.Windows.Controls.TreeViewItem{Header=label,IsExpanded=false,Tag=key,Margin=new Thickness(0,2,0,2),Padding=new Thickness(2)};foreach(var module in modules)group.Items.Add(module);return group;}
  PermissionTree.Items.Add(AddModule("dashboard","工作台",("view","查看")));
  PermissionTree.Items.Add(AddGroup("productData","产品资料",
   AddModule("productSearch","产品搜索",("view","查看")),
   AddModule("productArchive","产品档案",("view","查看"),("create","新增"),("edit","编辑"),("delete","删除")),
   AddModule("categoryArchive","分类档案",("view","查看"),("create","新增"),("edit","编辑"),("delete","删除"),("deleteUsedFields","删除已使用字段"))));
  PermissionTree.Items.Add(AddGroup("developmentData","开发资料",
   AddModule("developmentArchive","开发档案",("view","查看"),("create","新增"),("edit","编辑"),("delete","删除")),
   AddModule("developmentCategoryArchive","分类档案",("view","查看"),("create","新增"),("edit","编辑"),("delete","删除"),("deleteUsedFields","删除已使用字段"))));
  PermissionTree.Items.Add(AddModule("numbering","取号器",("view","查看"),("create","取号")));
  PermissionTree.Items.Add(AddModule("batchQuery","批量 OE 查询",("view","查询/历史查看"),("export","导出"),("configureExport","配置导出字段")));
  PermissionTree.Items.Add(AddGroup("userManagement","用户管理",
   AddModule("operationLogs","操作日志",("view","查看"))));
 }

 private void SetupFieldControls()
 {
  var root=DictionaryDynamicContent;
  DictionaryKind.Items.Clear();DictionaryKind.DisplayMemberPath=nameof(ProductFieldDto.Name);DictionaryKind.SelectionChanged+=DictionaryField_SelectionChanged;_addOptionButton=(System.Windows.Controls.Button)DictionaryToolbar.Children[2];
  _newFieldType.Style=(Style)FindResource("CompactPicker");_newFieldType.Items.Add(new System.Windows.Controls.ComboBoxItem{Content="下拉字段",Tag="Select"});_newFieldType.Items.Add(new System.Windows.Controls.ComboBoxItem{Content="文本字段",Tag="Text"});_newFieldType.Items.Add(new System.Windows.Controls.ComboBoxItem{Content="阶段里程碑",Tag="Milestone"});_newFieldType.SelectedIndex=0;
  var fieldInputs=new System.Windows.Controls.WrapPanel{Margin=new Thickness(0,0,0,10)};fieldInputs.Children.Add(new System.Windows.Controls.TextBlock{Text="新增字段",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});fieldInputs.Children.Add(_newFieldName);fieldInputs.Children.Add(_newFieldType);var add=new System.Windows.Controls.Button{Content="新增字段",Padding=new Thickness(12,7,12,7)};add.Click+=AddField_Click;fieldInputs.Children.Add(add);root.Children.Add(fieldInputs);
  var treeCard=new System.Windows.Controls.Border{Style=(Style)FindResource("FieldCard"),Padding=new Thickness(12),Margin=new Thickness(0,0,0,12)};var treeContent=new System.Windows.Controls.StackPanel();treeContent.Children.Add(new System.Windows.Controls.TextBlock{Text="字段与下拉选项",FontWeight=FontWeights.SemiBold,FontSize=14,Margin=new Thickness(0,0,0,6)});_fieldTree.MaxHeight=360;_fieldTree.ItemContainerStyle=(Style)FindResource("AppTreeViewItem");treeContent.Children.Add(_fieldTree);treeCard.Child=treeContent;root.Children.Add(treeCard);_fieldTree.SelectedItemChanged+=FieldTree_SelectionChanged;
  var edit=new System.Windows.Controls.WrapPanel();edit.Children.Add(_editFieldName);edit.Children.Add(_editFieldActive);var save=new System.Windows.Controls.Button{Content="保存字段",Padding=new Thickness(12,7,12,7),Margin=new Thickness(4,0,0,0)};save.Click+=SaveField_Click;edit.Children.Add(save);_deleteFieldButton=new System.Windows.Controls.Button{Content="删除字段",Padding=new Thickness(12,7,12,7),Margin=new Thickness(4,0,0,0),IsEnabled=false};_deleteFieldButton.Click+=DeleteField_Click;edit.Children.Add(_deleteFieldButton);var editCard=new System.Windows.Controls.Border{Style=(Style)FindResource("FieldCard"),Padding=new Thickness(12),Margin=new Thickness(0,0,0,12),Child=edit};_fieldEditPanel=edit;_fieldEditPanel.IsEnabled=false;root.Children.Add(editCard);
  _milestoneStagePanel.Children.Add(new System.Windows.Controls.TextBlock{Text="开发阶段模板",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});var stageToolbar=new System.Windows.Controls.WrapPanel();stageToolbar.Children.Add(_newMilestoneStageName);var stageAdd=new System.Windows.Controls.Button{Content="新增阶段",Padding=new Thickness(12,7,12,7)};stageAdd.Click+=AddMilestoneStage_Click;stageToolbar.Children.Add(stageAdd);_milestoneStagePanel.Children.Add(stageToolbar);_milestoneStageRows.Margin=new Thickness(0,8,0,0);_milestoneStagePanel.Children.Add(_milestoneStageRows);_milestoneStageCard=new System.Windows.Controls.Border{Style=(Style)FindResource("FieldCard"),Padding=new Thickness(12),Margin=new Thickness(0,0,0,12),Visibility=Visibility.Collapsed,Child=_milestoneStagePanel};root.Children.Add(_milestoneStageCard);
 }

 private void SetupProductViewControls(){_archiveAddButton=new(){Content="新增产品",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0),Visibility=Visibility.Collapsed};_archiveAddButton.Click+=NewProduct_Click;_archiveEditButton=new(){Content="编辑所选",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0),Visibility=Visibility.Collapsed};_archiveEditButton.Click+=EditProduct_Click;_archiveDeleteButton=new(){Content="删除所选",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0),Visibility=Visibility.Collapsed};_archiveDeleteButton.Click+=DeleteProduct_Click;_archiveImportButton=new(){Content="Excel 导入",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0),Visibility=Visibility.Collapsed};_archiveImportButton.Click+=Import_Click;_archiveRefreshButton=new(){Content="强制刷新",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0),Visibility=Visibility.Collapsed};_archiveRefreshButton.Click+=ForceRefreshArchive_Click;_columnsButton=new(){Content="列表显示设置",Padding=new Thickness(12,7,12,7),Margin=new Thickness(6,0,6,0)};_columnsButton.Click+=OpenListSettings_Click;var morePanel=new System.Windows.Controls.StackPanel{Margin=new Thickness(8),MinWidth=160};foreach(var b in new[]{_archiveAddButton,_archiveEditButton,_archiveDeleteButton,_archiveImportButton,_archiveRefreshButton,_columnsButton}){b.HorizontalContentAlignment=System.Windows.HorizontalAlignment.Left;b.Margin=new Thickness(2);b.Background=System.Windows.Media.Brushes.Transparent;b.BorderThickness=new Thickness(0);b.Foreground=(System.Windows.Media.Brush)FindResource("App.Brush.Text");morePanel.Children.Add(b);}_moreActionsPopup=new System.Windows.Controls.Primitives.Popup{PlacementTarget=MoreActionsButton,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,Child=new System.Windows.Controls.Border{Background=(System.Windows.Media.Brush)FindResource("App.Brush.Surface"),BorderBrush=(System.Windows.Media.Brush)FindResource("App.Brush.Outline"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(4),Child=morePanel}};ProductHeroImage.MouseLeftButtonUp+=(_,_)=>{if(ProductHeroImage.Source is not null)new ImageZoomWindow(ProductHeroImage.Source){Owner=this}.ShowDialog();};NewUsername.TextChanged+=(_,_)=>NewUsernameHint.Visibility=NewUsername.Text.Length==0?Visibility.Visible:Visibility.Collapsed;NewUsername.PreviewTextInput+=(_,e)=>e.Handled=!System.Text.RegularExpressions.Regex.IsMatch(e.Text,@"^[A-Za-z0-9]+$");EditUsername.PreviewTextInput+=(_,e)=>e.Handled=!System.Text.RegularExpressions.Regex.IsMatch(e.Text,@"^[A-Za-z0-9]+$");NewDisplayName.TextChanged+=(_,_)=>NewDisplayNameHint.Visibility=NewDisplayName.Text.Length==0?Visibility.Visible:Visibility.Collapsed;NewUserPassword.PasswordChanged+=(_,_)=>NewPasswordHint.Visibility=NewUserPassword.Password.Length==0?Visibility.Visible:Visibility.Collapsed;}
   private void SetupListSettingsControls(){var host=(System.Windows.Controls.Grid)ProductsPanel.Parent;var panel=new System.Windows.Controls.Grid{Visibility=Visibility.Collapsed};panel.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty,"App.Brush.Background");panel.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=GridLength.Auto});panel.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=new GridLength(1,GridUnitType.Star)});panel.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=GridLength.Auto});var header=new System.Windows.Controls.StackPanel{Margin=new Thickness(12,8,12,8)};header.Children.Add(new System.Windows.Controls.TextBlock{Text="列表显示设置",FontSize=22,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});_listSettingsTabs=new System.Windows.Controls.TabControl{Height=42,Margin=new Thickness(0,6,0,6)};_listSettingsTabs.Items.Add(new System.Windows.Controls.TabItem{Header="产品档案",Tag="product"});_listSettingsTabs.Items.Add(new System.Windows.Controls.TabItem{Header="开发档案",Tag="development"});_listSettingsTabs.SelectionChanged+=ListSettingsTabs_SelectionChanged;header.Children.Add(_listSettingsTabs);var description=new System.Windows.Controls.TextBlock{Text="勾选要显示的字段，使用拖动手柄或上移、下移按钮调整顺序。"};description.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,"App.Brush.TextSecondary");header.Children.Add(description);panel.Children.Add(header);var scroll=new System.Windows.Controls.ScrollViewer{VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Disabled,Margin=new Thickness(12,0,12,0)};scroll.Content=_listColumnChoices;System.Windows.Controls.Grid.SetRow(scroll,1);panel.Children.Add(scroll);var footer=new System.Windows.Controls.Border{Padding=new Thickness(12,8,12,8),BorderThickness=new Thickness(0,1,0,0)};footer.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty,"App.Brush.OutlineVariant");footer.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,"App.Brush.Surface");var save=new System.Windows.Controls.Button{Content="保存设置",Style=(Style)FindResource("PrimaryButton"),HorizontalAlignment=HorizontalAlignment.Left};save.Click+=SaveListSettings_Click;footer.Child=save;System.Windows.Controls.Grid.SetRow(footer,2);panel.Children.Add(footer);host.Children.Add(panel);_listSettingsPanel=panel;}
 private System.Windows.Controls.Grid _listSettingsPanel=null!;
  private System.Windows.Controls.TabControl _listSettingsTabs=null!;

 private Dictionary<string,string> ReadClientSettings(){try{return JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(_settingsPath))??new(StringComparer.Ordinal);}catch{return new(StringComparer.Ordinal);}}
 private void WriteClientSettings(Dictionary<string,string> settings){Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);File.WriteAllText(_settingsPath,JsonSerializer.Serialize(settings),new UTF8Encoding(false));}
 private void LoadClientSettings(){var settings=ReadClientSettings();if(Uri.TryCreate(settings.GetValueOrDefault("apiBaseUrl"),UriKind.Absolute,out var address))ApiUrl.Text=address.ToString().TrimEnd('/');if(!bool.TryParse(settings.GetValueOrDefault("rememberPassword"),out var remember)||!remember)return;try{var decrypted=System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(settings["credentials"]),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);var credentials=JsonSerializer.Deserialize<RememberedCredentials>(decrypted);if(credentials is null)return;Username.Text=credentials.Username;Password.Password=credentials.Password;RememberPassword.IsChecked=true;}catch{settings.Remove("credentials");settings.Remove("rememberPassword");WriteClientSettings(settings);}}
 private void SaveApiAddress(){var settings=ReadClientSettings();settings["apiBaseUrl"]=ApiUrl.Text.TrimEnd('/');WriteClientSettings(settings);}
 private void SaveRememberedCredentials(string username,string password){var settings=ReadClientSettings();settings["apiBaseUrl"]=ApiUrl.Text.TrimEnd('/');if(RememberPassword.IsChecked==true){var plain=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new RememberedCredentials(username,password)));settings["credentials"]=Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(plain,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));settings["rememberPassword"]="true";}else{settings.Remove("credentials");settings.Remove("rememberPassword");}WriteClientSettings(settings);}
 private void RememberPassword_Unchecked(object sender,RoutedEventArgs e){var settings=ReadClientSettings();settings.Remove("credentials");settings.Remove("rememberPassword");WriteClientSettings(settings);}
 private void ConfigureApiClient(){var address=new Uri(ApiUrl.Text.TrimEnd('/')+"/");if(_http.BaseAddress?.AbsoluteUri!=address.AbsoluteUri){_http.Dispose();_http=new HttpClient(new BusyHttpHandler(_busyOverlay)){BaseAddress=address,Timeout=TimeSpan.FromMinutes(6)};_http.DefaultRequestHeaders.Authorization=string.IsNullOrWhiteSpace(_token)?null:new AuthenticationHeaderValue("Bearer",_token);}}
 private void SetAuth(){_http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",_token);}
 private bool Has(string permission)=>_isAdministrator||_permissions.Contains(permission,StringComparer.Ordinal);

  private async void Login_Click(object sender,RoutedEventArgs e)
  {
   try
   {
    _imageCache.Clear();SaveApiAddress();ConfigureApiClient();var loginName=Username.Text.Trim();var response=await _http.PostAsJsonAsync("api/auth/login",new LoginRequest(loginName,Password.Password));
    if(!response.IsSuccessStatusCode){var detail=await response.Content.ReadAsStringAsync();var message=response.StatusCode==System.Net.HttpStatusCode.Unauthorized?"用户名或密码错误。":$"服务端返回 HTTP {(int)response.StatusCode}，请确认地址指向产品资源管理 API。";throw new Exception(string.IsNullOrWhiteSpace(detail)?message:$"{message} {detail}");}
    var data=await response.Content.ReadFromJsonAsync<LoginResponse>()??throw new Exception("登录响应无效");SaveRememberedCredentials(loginName,Password.Password);_token=data.Token;_role=data.Role;_username=data.Username;_isAdministrator=data.IsAdministrator;_isRootAdmin=data.IsRootAdmin;_permissions=(data.Permissions??[]).ToArray();SetAuth();UserLabel.Text=data.Username+(_isAdministrator?" · 管理员":"");LoginPanel.Visibility=Visibility.Collapsed;Workspace.Visibility=Visibility.Visible;NavigationColumn.Width=new GridLength(225);NavigationPanel.Visibility=Visibility.Visible;
    DashboardNav.Visibility=Has("dashboard.view")?Visibility.Visible:Visibility.Collapsed;SearchNav.Visibility=Has("productSearch.view")?Visibility.Visible:Visibility.Collapsed;BatchNav.Visibility=Has("batchQuery.view")?Visibility.Visible:Visibility.Collapsed;BatchExportOriginalButton.Visibility=Has("batchQuery.export")?Visibility.Visible:Visibility.Collapsed;BatchExportDetailButton.Visibility=Has("batchQuery.export")?Visibility.Visible:Visibility.Collapsed;BatchExportFieldsButton.Visibility=Has("batchQuery.configureExport")?Visibility.Visible:Visibility.Collapsed;FuzzyMatchToggle.IsEnabled=Has("batchQuery.view");FuzzyThresholdButton.IsEnabled=Has("batchQuery.view");NumberingNav.Visibility=Has("numbering.view")?Visibility.Visible:Visibility.Collapsed;ProductArchiveNav.Visibility=Has("productArchive.view")?Visibility.Visible:Visibility.Collapsed;CategoryArchiveNav.Visibility=Has("categoryArchive.view")?Visibility.Visible:Visibility.Collapsed;DevelopmentArchiveNav.Visibility=Has("developmentArchive.view")?Visibility.Visible:Visibility.Collapsed;DevelopmentCategoryArchiveNav.Visibility=Has("developmentCategoryArchive.view")?Visibility.Visible:Visibility.Collapsed;var canViewLogs=_isAdministrator||Has("operationLogs.view");OperationLogsNav.Visibility=canViewLogs?Visibility.Visible:Visibility.Collapsed;UserCreateNav.Visibility=_isAdministrator?Visibility.Visible:Visibility.Collapsed;RoleNav.Visibility=_isAdministrator?Visibility.Visible:Visibility.Collapsed;PermissionNav.Visibility=_isAdministrator?Visibility.Visible:Visibility.Collapsed;UserGroupExpander.Visibility=canViewLogs?Visibility.Visible:Visibility.Collapsed;
    await LoadBatchQuerySettingsAsync();await LoadListSettingsAsync();await LoadPageSettingsAsync();if(_isAdministrator)await LoadRolesAsync();
    Status.Text="";
    var landingPage=Has("dashboard.view")?"dashboard":Has("productSearch.view")?"products":Has("productArchive.view")?"productArchive":Has("developmentArchive.view")?"developmentArchive":Has("categoryArchive.view")?"categoryArchive":Has("developmentCategoryArchive.view")?"developmentCategoryArchive":Has("numbering.view")?"numbering":"products";
    SetActivePanel(landingPage);
    if(landingPage=="dashboard"){_archiveMode=false;_developmentMode=false;SetNavigationSelection("dashboard");UpdateBreadcrumb("dashboard");await LoadDashboardAsync();}
    else if(landingPage=="products"){_archiveMode=false;_developmentMode=false;SetNavigationSelection("products");await LoadSearchFieldsAsync();_page=1;await LoadProductsAsync();}
    else if(landingPage=="productArchive"){_archiveMode=true;_developmentMode=false;SetNavigationSelection("productArchive");await LoadSearchFieldsAsync();_loadingPageSizes=true;SearchPageSizeCombo.SelectedIndex=Array.IndexOf(new[]{20,50,100,200,0},_archivePageSize);_loadingPageSizes=false;_page=1;await LoadProductsAsync();}
    else if(landingPage=="developmentArchive"){_archiveMode=false;_developmentMode=true;SetNavigationSelection("developmentArchive");await LoadDevelopmentFieldsAsync();_page=1;await LoadProductsAsync();}
    else if(landingPage=="categoryArchive"){PageTitle.Text="产品分类档案";SetNavigationSelection("categoryArchive");_developmentCategoryMode=false;await LoadDictionaryAsync();}
    else if(landingPage=="developmentCategoryArchive"){PageTitle.Text="开发分类档案";SetNavigationSelection("developmentCategoryArchive");_developmentCategoryMode=true;await LoadDictionaryAsync();}
    else if(landingPage=="numbering"){SetNavigationSelection("numbering");await LoadNumberRecordsAsync();}
    if(landingPage!="dashboard")UpdateBreadcrumb(PageTitle.Text is "产品分类档案"?"categoryArchive":PageTitle.Text is "开发分类档案"?"developmentCategoryArchive":_developmentMode?"developmentArchive":_archiveMode?"productArchive":"products");
    ApplyProductContentLayout();
   }
   catch(Exception ex){LoginStatus.Text=ex.Message;LoginStatus.Visibility=Visibility.Visible;}
  }
 private async void Logout_Click(object sender,RoutedEventArgs e){try{await _http.PostAsync("api/auth/logout",null);}catch{} _token="";_http.DefaultRequestHeaders.Authorization=null;SetActivePanel("");Workspace.Visibility=Visibility.Collapsed;NavigationPanel.Visibility=Visibility.Collapsed;NavigationColumn.Width=new GridLength(0);LoginPanel.Visibility=Visibility.Visible;}

  private async void Navigate_Click(object sender,RoutedEventArgs e)
  {
   if(sender is not FrameworkElement element)return;var page=element.Tag?.ToString();if(page is null)return;
   if((page=="batchQuery"&&!Has("batchQuery.view"))||(page=="productArchive"&&!Has("productArchive.view"))||(page=="categoryArchive"&&!Has("categoryArchive.view"))||(page=="developmentArchive"&&!Has("developmentArchive.view"))||(page=="developmentCategoryArchive"&&!Has("developmentCategoryArchive.view"))||(page=="operationLogs"&&!_isAdministrator&&!Has("operationLogs.view")))return;
   if(page=="changePassword"){await ChangeMyPasswordAsync();return;}
   SetActivePanel(page);
   if(page=="listSettings")_listSettingsDevelopment=_developmentMode;_archiveMode=page=="productArchive";_developmentMode=page=="developmentArchive";_developmentCategoryMode=page=="developmentCategoryArchive";_archiveAddButton.Content=_developmentMode?"新增开发档案":"新增产品";
   _archiveAddButton.Visibility=(_archiveMode&&Has("productArchive.create")||_developmentMode&&Has("developmentArchive.create"))?Visibility.Visible:Visibility.Collapsed;_archiveEditButton.Visibility=(_archiveMode&&Has("productArchive.edit")||_developmentMode&&Has("developmentArchive.edit"))?Visibility.Visible:Visibility.Collapsed;_archiveDeleteButton.Visibility=(_archiveMode&&Has("productArchive.delete")||_developmentMode&&Has("developmentArchive.delete"))?Visibility.Visible:Visibility.Collapsed;_archiveImportButton.Visibility=_archiveMode&&Has("productArchive.create")?Visibility.Visible:Visibility.Collapsed;_archiveRefreshButton.Visibility=_archiveMode||_developmentMode?Visibility.Visible:Visibility.Collapsed;NumberingAddButton.Visibility=Has("numbering.create")?Visibility.Visible:Visibility.Collapsed;
   SetNavigationSelection(page);ProductDetailsPanel.Visibility=_archiveMode?Visibility.Collapsed:Visibility.Visible;ProductHeroPanel.Visibility=_archiveMode||_developmentMode?Visibility.Collapsed:Visibility.Visible;ProductsHeading.Text=_developmentMode?"开发档案":_archiveMode?"产品档案":"产品搜索";
   PageTitle.Text=page switch{"dashboard"=>"工作台","categoryArchive"=>"产品分类档案","developmentCategoryArchive"=>"开发分类档案","developmentArchive"=>"开发档案","productArchive"=>"产品档案","batchQuery"=>"批量 OE 查询","numbering"=>"取号器","permissions"=>"权限管理","users"=>"用户管理","roles"=>"角色管理","operationLogs"=>"操作日志","listSettings"=>"列表显示设置",_=>"产品搜索"};
   UpdateBreadcrumb(page);
   SetPageStatus(page);
   if(page=="dashboard")await LoadDashboardAsync();
   if(page is "products" or "productArchive" or "developmentArchive")
   {
    await LoadListSettingsAsync(_developmentMode);if(_developmentMode)await LoadDevelopmentFieldsAsync();else await LoadSearchFieldsAsync();
    _loadingPageSizes=true;SearchPageSizeCombo.SelectedIndex=Array.IndexOf(new[]{20,50,100,200,0},_archiveMode||_developmentMode?_archivePageSize:_searchPageSize);_loadingPageSizes=false;PageJumpText.IsEnabled=(_archiveMode||_developmentMode?_archivePageSize:_searchPageSize)>0;_page=1;await LoadProductsAsync();
   }
   if(page=="numbering")await LoadNumberRecordsAsync();if(page is "categoryArchive" or "developmentCategoryArchive")await LoadDictionaryAsync();if(page is "users" or "permissions" or "roles"){await LoadRolesAsync();if(page is "users" or "permissions")await LoadUsersAsync();}if(page=="operationLogs"){_operationLogsPage=1;await LoadOperationLogsAsync();}if(page=="listSettings"){_listSettingsTabs.SelectedIndex=_listSettingsDevelopment?1:0;await LoadListSettingsAsync(_listSettingsDevelopment);}ApplyProductContentLayout();
  }
  // 所有页面共享的唯一可见性开关：page="" 表示全部折叠（登出/登录前置）。
  private void SetActivePanel(string page){
   DashboardPanel.Visibility=page=="dashboard"?Visibility.Visible:Visibility.Collapsed;
   ProductsPanel.Visibility=page is "products" or "productArchive" or "developmentArchive"?Visibility.Visible:Visibility.Collapsed;
   BatchPanel.Visibility=page=="batchQuery"?Visibility.Visible:Visibility.Collapsed;
   ImportPanel.Visibility=Visibility.Collapsed;
   NumberingPanel.Visibility=page=="numbering"?Visibility.Visible:Visibility.Collapsed;
   DictionaryPanel.Visibility=page is "categoryArchive" or "developmentCategoryArchive"?Visibility.Visible:Visibility.Collapsed;
   UsersPanel.Visibility=page=="users"&&_isAdministrator?Visibility.Visible:Visibility.Collapsed;
   PermissionsPanel.Visibility=page=="permissions"&&_isAdministrator?Visibility.Visible:Visibility.Collapsed;
   RolesPanel.Visibility=page=="roles"&&_isAdministrator?Visibility.Visible:Visibility.Collapsed;
   OperationLogsPanel.Visibility=page=="operationLogs"&&(_isAdministrator||Has("operationLogs.view"))?Visibility.Visible:Visibility.Collapsed;
   _listSettingsPanel.Visibility=page=="listSettings"?Visibility.Visible:Visibility.Collapsed;
  }
  private void SetNavigationSelection(string page){foreach(var button in new[]{DashboardNav,SearchNav,BatchNav,NumberingNav,ProductArchiveNav,CategoryArchiveNav,DevelopmentArchiveNav,DevelopmentCategoryArchiveNav,UserCreateNav,RoleNav,PermissionNav,OperationLogsNav,ListSettingsNav,ChangePasswordNav}){var active=Equals(button.Tag?.ToString(),page);if(active){button.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty,"App.Brush.NavigationActive");button.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty,"App.Brush.OnNavigationActive");}else{button.ClearValue(System.Windows.Controls.Control.BackgroundProperty);button.ClearValue(System.Windows.Controls.Control.ForegroundProperty);}}}
  private void UpdateBreadcrumb(string page){
   var label=page switch{
    "dashboard"=>"工作台","products"=>"产品搜索","productArchive"=>"产品档案","developmentArchive"=>"开发档案",
    "batchQuery"=>"批量 OE 查询","numbering"=>"取号器","categoryArchive"=>"产品分类档案","developmentCategoryArchive"=>"开发分类档案",
    "users"=>"用户管理","roles"=>"角色管理","permissions"=>"权限管理","operationLogs"=>"操作日志",
    "listSettings"=>"列表显示设置",_=>"产品搜索"};
   BreadcrumbCurrent.Text="/ "+label;
  }
  private void SetPageStatus(string page)
  {
   Status.Text = page switch
   {
    "dashboard"=>"正在加载工作台…",
    "products" or "productArchive" or "developmentArchive"=>"正在加载档案…",
    "numbering"=>"正在加载取号记录…",
    "categoryArchive" or "developmentCategoryArchive"=>"正在加载字段…",
    "operationLogs"=>"正在加载操作日志…",
    "users"=>"正在加载用户…",
    "roles"=>"正在加载角色…",
    _=>""
   };
  }
  private void MoreActionsButton_Click(object sender,RoutedEventArgs e){if(_moreActionsPopup is null)return;_moreActionsPopup.IsOpen=!_moreActionsPopup.IsOpen;}
  private void SearchText_KeyDown(object sender,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Enter){Search_Click(sender,new RoutedEventArgs());e.Handled=true;}}
  private void QuickFilter_Click(object sender,RoutedEventArgs e){
   if(sender is not System.Windows.Controls.Primitives.ToggleButton chip)return;
   var tag=chip.Tag?.ToString();
   if(tag=="active"){ShowInactive.IsChecked=chip.IsChecked==false;_page=1;_=LoadProductsAsync();}
   else if(tag=="oe"||tag=="customer"){if(_searchFieldChecks.TryGetValue(tag??"",out var check))check.IsChecked=chip.IsChecked==true;_page=1;_=LoadProductsAsync();}
   else if(tag=="image"){_page=1;_=LoadProductsAsync();}
  }
  private async Task LoadDashboardAsync(){
   try{
    DashboardSkeleton.Visibility=Visibility.Visible;
    var fields=await _http.GetFromJsonAsync<ProductListSettingsDto>("api/me/product-list-columns");
    MetricFields.Text=fields?.SelectedColumns.Count.ToString()??"—";
    MetricColumns.Text=fields?.AvailableColumns.Count.ToString()??"—";
    var products=await _http.GetFromJsonAsync<ProductPageDto>("api/products?q=&page=1&pageSize=1&fields=sku,oe");
    MetricProducts.Text=products?.Total.ToString()??"—";
    var numbers=await _http.GetFromJsonAsync<NumberPageDto>("api/numbering?page=1&pageSize=1");
    MetricNumbers.Text=numbers?.Total.ToString()??"—";
    Status.Text=$"共 {MetricProducts.Text} 个产品 · {MetricNumbers.Text} 条取号记录";
    DashboardSkeleton.Visibility=Visibility.Collapsed;
   }catch(Exception ex){DashboardSkeleton.Visibility=Visibility.Collapsed;_toast.Error($"工作台数据加载失败：{ex.Message}");}
  }
  private async Task LoadListSettingsAsync(bool? development=null){var dev=development??_developmentMode;var scope=dev?"?scope=development":"";_columnSettings=await _http.GetFromJsonAsync<ProductListSettingsDto>("api/me/product-list-columns"+scope);_columnWidths=new((await _http.GetFromJsonAsync<ProductColumnWidthsDto>("api/me/product-list-widths"+scope))?.Widths??new Dictionary<string,double>());BuildListColumnChoices();}
  private async void ListSettingsTabs_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(!ReferenceEquals(sender,_listSettingsTabs)||_listSettingsPanel is null||_listSettingsPanel.Visibility!=Visibility.Visible)return;_listSettingsDevelopment=_listSettingsTabs.SelectedIndex==1;await LoadListSettingsAsync(_listSettingsDevelopment);}
 private void BuildListColumnChoices(){if(_columnSettings is null)return;_listColumnChoices.Children.Clear();foreach(var key in _columnSettings.SelectedColumns.Concat(_columnSettings.AvailableColumns.Select(x=>x.Key)).Distinct(StringComparer.Ordinal)){var column=_columnSettings.AvailableColumns.FirstOrDefault(x=>x.Key==key);if(column is null)continue;var check=new System.Windows.Controls.CheckBox{Content=column.Name+(column.IsCustom?" · 自定义":""),Tag=column.Key,IsChecked=_columnSettings.SelectedColumns.Contains(column.Key,StringComparer.Ordinal),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0),MinHeight=40};var row=new System.Windows.Controls.Border{Tag=column.Key,AllowDrop=true,Padding=new Thickness(8,2,8,2),Margin=new Thickness(0,0,0,6),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(0),Background=(Brush)FindResource("App.Brush.Surface")};row.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty,"App.Brush.OutlineVariant");var layout=new System.Windows.Controls.Grid();layout.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(40)});layout.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});layout.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=GridLength.Auto});var handle=new System.Windows.Controls.TextBlock{Text="⠿",FontSize=18,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Cursor=System.Windows.Input.Cursors.SizeAll,ToolTip="拖动以调整顺序"};handle.PreviewMouseLeftButtonDown+=ListColumn_PreviewMouseDown;handle.PreviewMouseMove+=ListColumn_PreviewMouseMove;System.Windows.Controls.Grid.SetColumn(handle,0);layout.Children.Add(handle);System.Windows.Controls.Grid.SetColumn(check,1);layout.Children.Add(check);var actions=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};var up=new System.Windows.Controls.Button{Content="上移",Style=(Style)FindResource("TextButton"),Padding=new Thickness(8,4,8,4),MinHeight=32,ToolTip="上移字段"};up.Click+=(_,_)=>MoveColumn(row,-1);var down=new System.Windows.Controls.Button{Content="下移",Style=(Style)FindResource("TextButton"),Padding=new Thickness(8,4,8,4),MinHeight=32,ToolTip="下移字段"};down.Click+=(_,_)=>MoveColumn(row,1);actions.Children.Add(up);actions.Children.Add(down);System.Windows.Controls.Grid.SetColumn(actions,2);layout.Children.Add(actions);row.Child=layout;row.PreviewMouseLeftButtonDown+=ListColumn_RowMouseDown;row.PreviewMouseMove+=ListColumn_PreviewMouseMove;row.DragOver+=ListColumn_DragOver;row.DragLeave+=ListColumn_DragLeave;row.Drop+=ListColumn_Drop;_listColumnChoices.Children.Add(row);}}
 private void ListColumn_PreviewMouseDown(object sender,System.Windows.Input.MouseButtonEventArgs e){_dragStart=e.GetPosition(null);var current=sender as System.Windows.DependencyObject;while(current is not null&&current is not System.Windows.Controls.Border)current=System.Windows.Media.VisualTreeHelper.GetParent(current);_dragColumn=current as System.Windows.Controls.Border;}
 private void ListColumn_RowMouseDown(object sender,System.Windows.Input.MouseButtonEventArgs e){if(e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase){_dragColumn=null;return;}_dragStart=e.GetPosition(null);_dragColumn=sender as System.Windows.Controls.Border;}
 private void ListColumn_PreviewMouseMove(object sender,System.Windows.Input.MouseEventArgs e){if(e.LeftButton!=System.Windows.Input.MouseButtonState.Pressed||_dragColumn is null)return;var p=e.GetPosition(null);if(Math.Abs(p.X-_dragStart.X)>5||Math.Abs(p.Y-_dragStart.Y)>5)System.Windows.DragDrop.DoDragDrop(_dragColumn,_dragColumn,DragDropEffects.Move);}
 private void ListColumn_DragOver(object sender,System.Windows.DragEventArgs e){if(sender is not System.Windows.Controls.Border target)return;var y=e.GetPosition(target).Y;target.BorderThickness=y<target.ActualHeight/2?new Thickness(0,2,0,0):new Thickness(0,0,0,2);target.BorderBrush=(Brush)FindResource("App.Brush.Primary");e.Effects=DragDropEffects.Move;e.Handled=true;}
 private void ListColumn_DragLeave(object sender,System.Windows.DragEventArgs e){if(sender is System.Windows.Controls.Border row){row.BorderThickness=new Thickness(0);row.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);}}
 // 按鼠标落点位于目标行的上半部或下半部计算插入位置。
 private void ListColumn_Drop(object sender,System.Windows.DragEventArgs e){if(sender is not System.Windows.Controls.Border target||e.Data.GetData(typeof(System.Windows.Controls.Border)) is not System.Windows.Controls.Border source||source==target)return;var sourceIndex=_listColumnChoices.Children.IndexOf(source);var targetIndex=_listColumnChoices.Children.IndexOf(target);var insertAfter=e.GetPosition(target).Y>=target.ActualHeight/2;_listColumnChoices.Children.Remove(source);if(sourceIndex<targetIndex)targetIndex--;var insertIndex=Math.Clamp(targetIndex+(insertAfter?1:0),0,_listColumnChoices.Children.Count);_listColumnChoices.Children.Insert(insertIndex,source);ListColumn_DragLeave(target,e);}
 private void MoveColumn(System.Windows.Controls.Border row,int delta){var index=_listColumnChoices.Children.IndexOf(row);var target=index+delta;if(target<0||target>=_listColumnChoices.Children.Count)return;_listColumnChoices.Children.Remove(row);_listColumnChoices.Children.Insert(target,row);}
  private async void SaveListSettings_Click(object sender,RoutedEventArgs e){var ordered=_listColumnChoices.Children.OfType<System.Windows.Controls.Border>().Select(x=>x.Child).OfType<System.Windows.Controls.Grid>().SelectMany(x=>x.Children.OfType<System.Windows.Controls.CheckBox>()).Where(x=>x.IsChecked==true).Select(x=>(string)x.Tag).ToArray();if(ordered.Length==0){_toast.Warning("请至少保留一个显示字段");Status.Text="请至少保留一个显示字段";return;}var scope=_listSettingsDevelopment?"?scope=development":"";var response=await _http.PutAsJsonAsync("api/me/product-list-columns/order"+scope,new UpdateProductListOrderRequest(ordered));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_columnSettings=await response.Content.ReadFromJsonAsync<ProductListSettingsDto>();_toast.Success("列表显示设置已保存");if(ProductsPanel.Visibility==Visibility.Visible)await LoadProductsAsync();}
 private async void OpenListSettings_Click(object sender,RoutedEventArgs e){ProductsPanel.Visibility=Visibility.Collapsed;DictionaryPanel.Visibility=Visibility.Collapsed;UsersPanel.Visibility=Visibility.Collapsed;PermissionsPanel.Visibility=Visibility.Collapsed;RolesPanel.Visibility=Visibility.Collapsed;BatchPanel.Visibility=Visibility.Collapsed;ImportPanel.Visibility=Visibility.Collapsed;_listSettingsPanel.Visibility=Visibility.Visible;_listSettingsDevelopment=_developmentMode;_listSettingsTabs.SelectedIndex=_listSettingsDevelopment?1:0;SetNavigationSelection("listSettings");PageTitle.Text="列表显示设置";await LoadListSettingsAsync(_listSettingsDevelopment);}

  private async Task LoadPageSettingsAsync(){var settings=await _http.GetFromJsonAsync<ProductPageSettingsDto>("api/me/product-page-settings")??new(20,20);_searchPageSize=settings.SearchPageSize;_archivePageSize=settings.ArchivePageSize;_loadingPageSizes=true;SearchPageSizeCombo.SelectedIndex=Array.IndexOf(new[]{20,50,100,200,0},_searchPageSize);_loadingPageSizes=false;PageJumpText.IsEnabled=_searchPageSize>0;}
 private async void PageSize_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(_loadingPageSizes||string.IsNullOrEmpty(_token)||SearchPageSizeCombo.SelectedItem is not System.Windows.Controls.ComboBoxItem item)return;var size=item.Content?.ToString()=="全部"?0:int.TryParse(item.Content?.ToString(),out var parsed)?parsed:-1;if(size<0)return;if(_archiveMode||_developmentMode)_archivePageSize=size;else _searchPageSize=size;PageJumpText.IsEnabled=size>0;try{var response=await _http.PutAsJsonAsync("api/me/product-page-settings",new UpdateProductPageSettingsRequest(_searchPageSize,_archivePageSize));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_page=1;await LoadProductsAsync();}catch(Exception ex){Status.Text=ex.Message;}}
 private void SearchFilter_Click(object sender,RoutedEventArgs e)=>SearchFilterPopup.IsOpen=!SearchFilterPopup.IsOpen;
 // 标题行任意位置均可点击收展，避免透明按钮的命中范围受模板布局影响。
 private void NavigationHeader_PreviewMouseLeftButtonDown(object sender,System.Windows.Input.MouseButtonEventArgs e){if(sender is not System.Windows.DependencyObject source)return;for(var current=source;current is not null;current=System.Windows.Media.VisualTreeHelper.GetParent(current)){if(current is System.Windows.Controls.Expander expander){expander.IsExpanded=!expander.IsExpanded;e.Handled=true;return;}}}
   private async Task LoadSearchFieldsAsync(){var dynamicFields=await _http.GetFromJsonAsync<ProductFieldDto[]>("api/product-fields?purpose=search")??[];var settings=await _http.GetFromJsonAsync<SearchFieldSettingsDto>("api/me/search-fields")??new SearchFieldSettingsDto(["oe","customer"]);var selected=settings.SelectedFields.ToHashSet(StringComparer.Ordinal);_detailFieldDefinitions=dynamicFields;_loadingSearchFields=true;try{SearchFilterItems.Children.Clear();_searchFieldChecks.Clear();AddSearchField("oe","OE 号",selected.Contains("oe"));AddSearchField("customer","客户号",selected.Contains("customer"));foreach(var field in dynamicFields)AddSearchField("field:"+field.Id,field.Name,selected.Contains("field:"+field.Id)||field.SystemKey is not null&&selected.Contains(field.SystemKey));}finally{_loadingSearchFields=false;}}
  private async Task LoadDevelopmentFieldsAsync(){_detailFieldDefinitions=(await _http.GetFromJsonAsync<ProductFieldDto[]>("api/development/fields")??[]).Where(field=>field.IsActive).ToArray();var skuLabel=await _http.GetFromJsonAsync<DevelopmentSkuLabelDto>("api/development/sku-label");_developmentSkuLabel=string.IsNullOrWhiteSpace(skuLabel?.Label)?"SKU":skuLabel.Label;SearchFilterItems.Children.Clear();_searchFieldChecks.Clear();}
  // 仅复用表格和详情的展示模型，开发数据仍由独立 API 与数据表管理。
  private static ProductDto ToProductDto(DevelopmentRecordDto record)=>new(record.Id,record.Sku,"",null,null,null,record.IsActive,[],record.Images,null,record.CreatedAtUtc,record.UpdatedAtUtc,record.CreatedByUsername,record.UpdatedByUsername,record.FieldValuesById,[],record.Milestones,record.SelectedMilestoneFieldIds,record.OverallProgressPercent);
 private void AddSearchField(string key,string label,bool selected){var check=new System.Windows.Controls.CheckBox{Content=label,Tag=key,IsChecked=selected,Margin=new Thickness(4,3,10,3),MinWidth=90};check.Checked+=SearchField_Changed;check.Unchecked+=SearchField_Changed;_searchFieldChecks[key]=check;SearchFilterItems.Children.Add(check);}
 private async void SearchField_Changed(object sender,RoutedEventArgs e){if(_loadingSearchFields||string.IsNullOrEmpty(_token))return;await _searchFieldsSaveLock.WaitAsync();try{var selected=_searchFieldChecks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();var response=await _http.PutAsJsonAsync("api/me/search-fields",new SearchFieldSettingsDto(selected));if(!response.IsSuccessStatusCode)Status.Text="搜索字段设置保存失败："+await response.Content.ReadAsStringAsync();else _toast.Success("搜索字段设置已保存");}catch(Exception ex){_toast.Error("搜索字段设置保存失败："+ex.Message);Status.Text="搜索字段设置保存失败";}finally{_searchFieldsSaveLock.Release();}}
 private async void Search_Click(object sender,RoutedEventArgs e){_page=1;await LoadProductsAsync();}
 private async Task<bool> LoadProductsAsync(bool forceImageRefresh=false)
 {
  using var busy=_busyOverlay.Begin(_developmentMode?"正在加载开发档案…":_archiveMode?"正在加载产品档案…":"正在搜索产品…");
  try
  {
   if(forceImageRefresh)_imageCache.Clear();var pageSize=_archiveMode||_developmentMode?_archivePageSize:_searchPageSize;var query=SearchText.Text.Trim();
   if(!_archiveMode&&!_developmentMode&&query.Length==0)
   {
    ProductsGrid.ItemsSource=Array.Empty<ProductRow>();PageInfo.Text="请输入关键词后搜索";PageJumpText.Text="1";Status.Text="";DetailFields.Children.Clear();MilestoneDetailsPanel.Children.Clear();_currentDetailAttributes=[];DetailSku.Text="—";DetailBrand.Text="—";DetailOe.Text="";DetailCustomer.Text="";DetailDescription.Text="";DetailAuditLine.Text="";ImageThumbnails.ItemsSource=null;DevelopmentImageThumbnails.ItemsSource=null;ProductHeroImage.Source=null;ApplyProductColumns();_lastLoadedPage=_page;return true;
   }
   var q=Uri.EscapeDataString(query);var selected=string.Join(',',_searchFieldChecks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key));var fields=Uri.EscapeDataString(selected);var inactive=_archiveMode||ShowInactive.IsChecked==true;
   ProductPageDto result;
   if(_developmentMode){var developmentPage=await _http.GetFromJsonAsync<DevelopmentRecordPageDto>($"api/development/records?q={q}&page={_page}&pageSize={pageSize}&includeInactive={inactive}")??new(0,_page,pageSize,[]);result=new ProductPageDto(developmentPage.Total,developmentPage.Page,developmentPage.PageSize,developmentPage.Items.Select(ToProductDto).ToArray());}
   else result=await _http.GetFromJsonAsync<ProductPageDto>($"api/products?q={q}&page={_page}&pageSize={pageSize}&includeInactive={inactive}{(_archiveMode?"&view=archive":"")}&fields={fields}")??new(0,_page,pageSize,[]);
   var rows=result.Items.Select(x=>new ProductRow(x,_columnSettings)).ToArray();
   foreach(var row in rows){var image=row.Product.Images.FirstOrDefault(x=>x.IsPrimary)??row.Product.Images.FirstOrDefault();if(image is null)continue;try{row.Thumbnail=await _imageCache.GetBitmapAsync(_http,image.Id,development:_developmentMode);}catch{}}
   ApplyProductColumns();ProductsGrid.ItemsSource=rows;var pageCount=pageSize==0?(result.Total==0?0:1):(int)Math.Ceiling(result.Total/(double)pageSize);PageInfo.Text=pageSize==0?$"全部 · 共 {result.Total} 项 · 共 {pageCount} 页":$"第 {_page} 页 / 共 {pageCount} 页 · 共 {result.Total} 项";PageJumpText.Text=_page.ToString();PageJumpText.IsEnabled=pageSize>0;Status.Text=_developmentMode?$"{result.Total} 项开发档案":_archiveMode?$"{result.Total} 项产品档案":$"{result.Total} 个产品";_lastLoadedPage=_page;
   if(!_archiveMode){ProductsGrid.SelectedIndex=rows.Length>0?0:-1;if(ProductsGrid.SelectedItem is not null)ProductsGrid.ScrollIntoView(ProductsGrid.SelectedItem);}
   return true;
  }
  catch(Exception ex){_page=_lastLoadedPage;PageJumpText.Text=_lastLoadedPage.ToString();_toast.Error("加载失败，已保留上次结果："+ex.Message);Status.Text="加载失败，已保留上次结果";return false;}
 }
 private void ProductContentGrid_SizeChanged(object sender,SizeChangedEventArgs e)=>ApplyProductContentLayout();
 // 根据可用宽度切换列表/详情排列，避免窄窗口内容被挤压。
  private void ApplyProductContentLayout()
  {
   if(ProductContentGrid is null)return;var rows=ProductContentGrid.RowDefinitions;var columns=ProductContentGrid.ColumnDefinitions;if(rows.Count<3||columns.Count<3)return;
   var compact=!_archiveMode&&!_developmentMode&&ProductContentGrid.ActualWidth<1120;rows[0].Height=new GridLength(compact?1:1.15,GridUnitType.Star);rows[2].Height=new GridLength(compact?0.9:0.85,GridUnitType.Star);columns[0].Width=new GridLength(compact?1:1.1,GridUnitType.Star);columns[2].Width=new GridLength(compact?1:0.9,GridUnitType.Star);
   if(_archiveMode){ProductDetailsPanel.Visibility=Visibility.Collapsed;ProductHeroPanel.Visibility=Visibility.Collapsed;ProductsHeading.Text="产品档案";System.Windows.Controls.Grid.SetRow(ProductListPanel,0);System.Windows.Controls.Grid.SetColumn(ProductListPanel,0);System.Windows.Controls.Grid.SetRowSpan(ProductListPanel,3);System.Windows.Controls.Grid.SetColumnSpan(ProductListPanel,3);ProductGridSplitter.Visibility=Visibility.Collapsed;ProductRowSplitter.Visibility=Visibility.Collapsed;return;}
   if(_developmentMode)
   {
    ProductDetailsLayout.RowDefinitions[1].Height=new GridLength(0);
    ProductDetailContentGrid.RowDefinitions[1].Height=new GridLength(0);
    ImageThumbnails.Visibility=Visibility.Collapsed;
    ProductDetailsPanel.Visibility=Visibility.Visible;ProductHeroPanel.Visibility=Visibility.Collapsed;ProductsHeading.Text="开发档案";
    System.Windows.Controls.Grid.SetRow(ProductListPanel,0);System.Windows.Controls.Grid.SetColumn(ProductListPanel,0);System.Windows.Controls.Grid.SetRowSpan(ProductListPanel,3);System.Windows.Controls.Grid.SetColumnSpan(ProductListPanel,1);
    System.Windows.Controls.Grid.SetRow(ProductDetailsPanel,0);System.Windows.Controls.Grid.SetColumn(ProductDetailsPanel,2);System.Windows.Controls.Grid.SetRowSpan(ProductDetailsPanel,3);ProductGridSplitter.Visibility=Visibility.Visible;ProductRowSplitter.Visibility=Visibility.Collapsed;
    DetailBrandCard.Visibility=Visibility.Collapsed;System.Windows.Controls.Grid.SetColumnSpan(DetailSkuCard,2);OeDetailCard.Visibility=Visibility.Collapsed;CustomerDetailCard.Visibility=Visibility.Collapsed;DescriptionDetailCard.Visibility=Visibility.Collapsed;DevelopmentImageCard.Visibility=Visibility.Visible;return;
   }
   ProductDetailsLayout.RowDefinitions[1].Height=new GridLength(68);
   ProductDetailContentGrid.RowDefinitions[1].Height=new GridLength(68);
   ImageThumbnails.Visibility=Visibility.Visible;
   DetailBrandCard.Visibility=Visibility.Visible;System.Windows.Controls.Grid.SetColumnSpan(DetailSkuCard,1);OeDetailCard.Visibility=Visibility.Visible;CustomerDetailCard.Visibility=Visibility.Visible;DescriptionDetailCard.Visibility=Visibility.Visible;DevelopmentImageCard.Visibility=Visibility.Collapsed;ProductDetailsPanel.Visibility=Visibility.Visible;ProductHeroPanel.Visibility=Visibility.Visible;ProductsHeading.Text="产品搜索";
   System.Windows.Controls.Grid.SetColumnSpan(ProductListPanel,compact?3:1);System.Windows.Controls.Grid.SetRowSpan(ProductListPanel,1);System.Windows.Controls.Grid.SetRow(ProductHeroPanel,2);System.Windows.Controls.Grid.SetColumn(ProductHeroPanel,0);System.Windows.Controls.Grid.SetRow(ProductDetailsPanel,compact?2:0);System.Windows.Controls.Grid.SetColumn(ProductDetailsPanel,2);System.Windows.Controls.Grid.SetRowSpan(ProductDetailsPanel,compact?1:3);System.Windows.Controls.Grid.SetRow(ProductGridSplitter,compact?2:0);System.Windows.Controls.Grid.SetColumn(ProductGridSplitter,1);System.Windows.Controls.Grid.SetRowSpan(ProductGridSplitter,compact?1:3);System.Windows.Controls.Grid.SetColumnSpan(ProductGridSplitter,1);System.Windows.Controls.Grid.SetColumnSpan(ProductRowSplitter,compact?3:1);ProductGridSplitter.Visibility=compact?Visibility.Collapsed:Visibility.Visible;ProductRowSplitter.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  }
   private void ApplyProductColumns(){_columnKeys.Clear();ProductsGrid.Columns.Clear();var imageFactory=new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Image));imageFactory.SetValue(System.Windows.Controls.Image.WidthProperty,56d);imageFactory.SetValue(System.Windows.Controls.Image.HeightProperty,56d);imageFactory.SetValue(System.Windows.Controls.Image.StretchProperty,Stretch.Uniform);imageFactory.SetBinding(System.Windows.Controls.Image.SourceProperty,new System.Windows.Data.Binding(nameof(ProductRow.Thumbnail)));ProductsGrid.Columns.Add(new System.Windows.Controls.DataGridTemplateColumn{Header="图片",Width=_columnWidths.GetValueOrDefault("image",76),MinWidth=40,CanUserResize=true,CellTemplate=new System.Windows.DataTemplate{VisualTree=imageFactory}});_columnKeys[ProductsGrid.Columns[0]]="image";if(_columnSettings is null)return;foreach(var key in _columnSettings.SelectedColumns){var column=_columnSettings.AvailableColumns.FirstOrDefault(x=>x.Key==key);if(column is null)continue;var fieldId=key.StartsWith("field:",StringComparison.Ordinal)&&long.TryParse(key.AsSpan(6),out var parsedId)?parsedId:0;var field=_detailFieldDefinitions.FirstOrDefault(x=>x.Id==fieldId);var longValue=key is "oe" or "customer" or "description"||field?.SystemKey=="description";var factory=new System.Windows.FrameworkElementFactory(typeof(HighlightedTextBlock));factory.SetValue(HighlightedTextBlock.QueryProperty,SearchText.Text.Trim());factory.SetValue(HighlightedTextBlock.CompactProperty,key is "oe" or "customer");factory.SetValue(System.Windows.Controls.TextBlock.TextWrappingProperty,longValue?TextWrapping.Wrap:TextWrapping.NoWrap);factory.SetValue(System.Windows.Controls.TextBlock.TextTrimmingProperty,TextTrimming.None);factory.SetValue(System.Windows.Controls.TextBlock.TextAlignmentProperty,longValue?TextAlignment.Left:TextAlignment.Center);factory.SetValue(System.Windows.Controls.TextBlock.VerticalAlignmentProperty,longValue?VerticalAlignment.Top:VerticalAlignment.Center);factory.SetValue(System.Windows.Controls.TextBlock.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);factory.SetValue(System.Windows.FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("."){Converter=new ProductColumnValueConverter(key)});factory.SetBinding(HighlightedTextBlock.ValueProperty,new System.Windows.Data.Binding("."){Converter=new ProductColumnValueConverter(key)});var cell=new System.Windows.DataTemplate{VisualTree=factory};var cellStyle=new System.Windows.Style(typeof(System.Windows.Controls.DataGridCell));cellStyle.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Control.VerticalContentAlignmentProperty,longValue?VerticalAlignment.Top:VerticalAlignment.Center));cellStyle.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Control.PaddingProperty,new Thickness(4,2,4,2)));var header=new System.Windows.Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));header.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Center));header.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Control.VerticalContentAlignmentProperty,VerticalAlignment.Center));var width=_columnWidths.TryGetValue(key,out var savedWidth)?new System.Windows.Controls.DataGridLength(savedWidth):longValue&&key is not("oe" or "customer")?new System.Windows.Controls.DataGridLength(240):key=="oe"?new System.Windows.Controls.DataGridLength(190):key=="customer"?new System.Windows.Controls.DataGridLength(190):new System.Windows.Controls.DataGridLength(1,System.Windows.Controls.DataGridLengthUnitType.Auto);ProductsGrid.Columns.Add(new System.Windows.Controls.DataGridTemplateColumn{Header=column.Name,CellTemplate=cell,CellStyle=cellStyle,HeaderStyle=header,Width=width,MinWidth=40,CanUserResize=true});_columnKeys[ProductsGrid.Columns[^1]]=key;}}
 // 拖动列宽前记录当前宽度，只有实际拉动的列才保存到个人配置。
 private void ProductColumns_MouseDown(object sender,System.Windows.Input.MouseButtonEventArgs e)
 {
  if(e.ChangedButton==System.Windows.Input.MouseButton.Left)_columnWidthsBeforeResize=_columnKeys.Keys.ToDictionary(x=>x,x=>x.ActualWidth);
 }
 private async void ProductColumns_MouseUp(object sender,System.Windows.Input.MouseButtonEventArgs e)
 {
  if(e.ChangedButton!=System.Windows.Input.MouseButton.Left||string.IsNullOrEmpty(_token))return;
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Background);
  var changed=_columnKeys.Where(x=>_columnWidthsBeforeResize.TryGetValue(x.Key,out var before)&&Math.Abs(x.Key.ActualWidth-before)>1)
   .ToDictionary(x=>x.Value,x=>Math.Clamp(x.Key.ActualWidth,40,3000));
  if(changed.Count==0)return;
  await _widthSaveLock.WaitAsync();
  try{var scope=_developmentMode?"?scope=development":"";var response=await _http.PutAsJsonAsync("api/me/product-list-widths"+scope,new ProductColumnWidthsDto(changed));if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());foreach(var item in changed)_columnWidths[item.Key]=item.Value;_toast.Success("列表列宽已保存");}
  catch(Exception ex){_toast.Error("列宽保存失败："+ex.Message);Status.Text="列宽保存失败";}
  finally{_widthSaveLock.Release();}
 }
  private async void ProductsGrid_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
  {
   if(_archiveMode||ProductsGrid.SelectedItem is not ProductRow row)return;
   var product=row.Product;
   if(!_developmentMode)
   {
    try
    {
     var fullProduct=await _http.GetFromJsonAsync<ProductDto>($"api/products/{row.Product.Id}");
     if(fullProduct is not null)product=fullProduct;
    }
    catch
    {
     // 搜索结果已有完整记录，单项详情请求失败时继续展示列表数据。
    }
    if(ProductsGrid.SelectedItem is not ProductRow selected||selected.Product.Id!=row.Product.Id)return;
   }
   DetailSkuLabel.Text=_developmentMode?_developmentSkuLabel:_detailFieldDefinitions.FirstOrDefault(field=>field.SystemKey=="sku")?.Name??"SKU";
   DetailBrandLabel.Text=_detailFieldDefinitions.FirstOrDefault(field=>field.SystemKey=="brand")?.Name??"品牌";
   DetailSku.Text=EmptyValue(product.Sku);
   DetailBrand.Text=EmptyValue(product.Brand);
   var descriptionField=_detailFieldDefinitions.FirstOrDefault(field=>field.SystemKey=="description");
   DetailDescriptionLabel.Text=descriptionField?.Name??"产品描述";
   DetailDescription.Text=product.FieldValuesById?.GetValueOrDefault(descriptionField?.Id.ToString()??"")??product.Description??"—";
   _currentDetailSearchTerm=SearchText.Text.Trim();
   SelectableDetailText.Paint(DetailSku,DetailSku.Text,_currentDetailSearchTerm);
   SelectableDetailText.Paint(DetailBrand,DetailBrand.Text,_currentDetailSearchTerm);
   SelectableDetailText.Paint(DetailDescription,DetailDescription.Text,_currentDetailSearchTerm);
   SelectableDetailText.PaintMatchedOes(DetailOe,product.OeNumbers,_currentDetailSearchTerm);
   SetOeHighlight(DetailCustomer,string.Join("、",product.CustomerNumbers??[]),_currentDetailSearchTerm);
   _currentDetailAttributes=_detailFieldDefinitions
    .Where(field=>field.Type!="Milestone"&&field.SystemKey is not("sku" or "brand" or "description"))
    .Select(field=>new DetailFieldRow(field.Name,product.FieldValuesById?.GetValueOrDefault(field.Id.ToString())))
    .ToArray();
   var created=product.CreatedAtUtc==default?"—":product.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
   var updated=product.UpdatedAtUtc==default?"—":product.UpdatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
   DetailAuditLine.Text=$"创建人：{EmptyValue(product.CreatedByUsername)}  |  创建时间：{created}  |  修改人：{EmptyValue(product.UpdatedByUsername)}  |  修改时间：{updated}";
   PopulateDetailFields();
   PopulateMilestoneDetails(product);
   var images=new List<ImageRow>();
   foreach(var image in product.Images.OrderByDescending(x=>x.IsPrimary).ThenBy(x=>x.SortOrder))
   {
    try{var bitmap=await _imageCache.GetBitmapAsync(_http,image.Id,development:_developmentMode);images.Add(new(image.Id,bitmap));}
    catch{}
   }
    if(_developmentMode){ImageThumbnails.ItemsSource=null;DevelopmentImageThumbnails.ItemsSource=images;}
    else{DevelopmentImageThumbnails.ItemsSource=null;ImageThumbnails.ItemsSource=images;ImageThumbnails.SelectedIndex=images.Count>0?0:-1;ProductHeroImage.Source=images.FirstOrDefault()?.Thumbnail;}
  }

  private static string EmptyValue(string? value)=>string.IsNullOrWhiteSpace(value)?"—":value;

  // 阶段卡片由档案快照数据动态生成，阶段名称不写入客户端。
  private void PopulateMilestoneDetails(ProductDto product)
  {
   MilestoneDetailsPanel.Children.Clear();
   MilestoneDetailsPanel.Visibility=_developmentMode?Visibility.Visible:Visibility.Collapsed;
   if(!_developmentMode)return;
   var milestones=product.DevelopmentMilestones??[];
   var primaryBrush=(Brush)FindResource("App.Brush.Primary");
   if(milestones.Count>1)
   {
    var stages=milestones.SelectMany(item=>item.Stages).ToArray();var overall=product.DevelopmentOverallProgressPercent;
    var summary=new System.Windows.Controls.StackPanel{Margin=new Thickness(0,0,0,12)};
    summary.Children.Add(new System.Windows.Controls.TextBlock{Text=$"开发阶段  {stages.Count(stage=>stage.IsCompleted)}/{stages.Length}  {DevelopmentProgressLabel(overall)}",FontWeight=FontWeights.SemiBold,FontSize=(double)FindResource("App.Font.H3"),Margin=new Thickness(2,4,2,6)});
    if(overall is int totalPercent)summary.Children.Add(CreateMilestoneProgressBar(totalPercent,7,0,primaryBrush));
    MilestoneDetailsPanel.Children.Add(summary);
   }
   foreach(var milestone in milestones)
   {
    var section=new System.Windows.Controls.StackPanel{Margin=new Thickness(0,0,0,12)};
    var heading=new System.Windows.Controls.DockPanel{LastChildFill=true,Margin=new Thickness(2,4,2,6)};
    heading.Children.Add(new System.Windows.Controls.TextBlock{Text=$"{milestone.FieldName}  {milestone.CompletedCount}/{milestone.Stages.Count}  {DevelopmentProgressLabel(milestone.OverallProgressPercent)}",FontWeight=FontWeights.SemiBold,FontSize=(double)FindResource(milestones.Count>1?"App.Font.B2":"App.Font.H3")});
    section.Children.Add(heading);
    if(milestone.OverallProgressPercent is int milestonePercent)section.Children.Add(CreateMilestoneProgressBar(milestonePercent,7,8,primaryBrush));
    foreach(var stage in milestone.Stages.OrderBy(item=>item.SortOrder))
    {
     var statusText=stage.Status switch{"Completed"=>"已完成","InProgress"=>"进行中","Delayed"=>"已延期","Blocked"=>"已阻塞",_=>"未开始"};
     var statusBrush=stage.Status switch{"Completed"=>(Brush)FindResource("App.Brush.Success"),"InProgress"=>(Brush)FindResource("App.Brush.Primary"),"Delayed"=>(Brush)FindResource("App.Brush.Warning"),"Blocked"=>(Brush)FindResource("App.Brush.Error"),_=>(Brush)FindResource("App.Brush.TextHint")};
     var card=new System.Windows.Controls.Border{Padding=new Thickness(10),Margin=new Thickness(0,0,0,6),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),BorderBrush=(Brush)FindResource("App.Brush.OutlineVariant"),Background=(Brush)FindResource("App.Brush.Surface")};
     var content=new System.Windows.Controls.StackPanel();
     var stageHeading=new System.Windows.Controls.Grid();stageHeading.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});stageHeading.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=GridLength.Auto});stageHeading.Children.Add(new System.Windows.Controls.TextBlock{Text=stage.Name,FontWeight=FontWeights.SemiBold,FontSize=(double)FindResource("App.Font.B1")});var stageStatus=new System.Windows.Controls.TextBlock{Text=statusText,Foreground=statusBrush,HorizontalAlignment=HorizontalAlignment.Right,FontSize=(double)FindResource("App.Font.B2")};System.Windows.Controls.Grid.SetColumn(stageStatus,1);stageHeading.Children.Add(stageStatus);content.Children.Add(stageHeading);
     content.Children.Add(new System.Windows.Controls.TextBlock{Text=$"负责人：{EmptyValue(stage.Owner)}    预计：{stage.DueDate?.ToString("yyyy-MM-dd")??"—"}    实际：{stage.CompletedDate?.ToString("yyyy-MM-dd")??"—"}",Margin=new Thickness(0,5,0,4),Foreground=(Brush)FindResource("App.Brush.TextSecondary"),FontSize=(double)FindResource("App.Font.B2")});
     if(!string.IsNullOrWhiteSpace(stage.Remark))content.Children.Add(new System.Windows.Controls.TextBlock{Text=$"备注：{stage.Remark}",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,5),Foreground=(Brush)FindResource("App.Brush.TextSecondary"),FontSize=(double)FindResource("App.Font.B2")});
     if(stage.ProgressPercent is int stagePercent)content.Children.Add(CreateMilestoneProgressBar(stagePercent,5,0,statusBrush));
     card.Child=content;
     if(Has("developmentArchive.edit"))
     {
      var menu=new System.Windows.Controls.ContextMenu{Style=(Style)FindResource("AppContextMenu")};
      var edit=new System.Windows.Controls.MenuItem{Header="编辑阶段",Style=(Style)FindResource("AppMenuItem"),Icon=new MaterialDesignThemes.Wpf.PackIcon{Kind=MaterialDesignThemes.Wpf.PackIconKind.PencilOutline,Width=16,Height=16}};edit.Click+=async(_,_)=>await EditMilestoneStageAsync(product.Id,milestone.FieldId,stage);menu.Items.Add(edit);
      var complete=new System.Windows.Controls.MenuItem{Header=stage.IsCompleted?"取消完成":"标记完成",Style=(Style)FindResource("AppMenuItem"),Icon=new MaterialDesignThemes.Wpf.PackIcon{Kind=MaterialDesignThemes.Wpf.PackIconKind.CheckOutline,Width=16,Height=16}};complete.Click+=async(_,_)=>await ToggleMilestoneCompletionAsync(product.Id,milestone.FieldId,stage);menu.Items.Add(complete);
      card.ContextMenu=menu;
     }
     section.Children.Add(card);
    }
    MilestoneDetailsPanel.Children.Add(section);
   }
  }

  // 所有开发进度统一使用三档状态文案，空进度按尚未开发显示。
  private static string DevelopmentProgressLabel(int? percent)
  {
   var value=Math.Clamp(percent??0,0,100);return value==100?"100% 已开发":value==0?"0% 未开发":$"开发中 · {value}%";
  }

  private System.Windows.FrameworkElement CreateMilestoneProgressBar(int value,double height,double bottom,Brush foreground)
  {
   var ratio=Math.Clamp(value,0,100);var bar=new System.Windows.Controls.Grid{Height=height,Margin=new Thickness(0,0,0,bottom),ClipToBounds=true};
   bar.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(ratio==0?0:ratio,GridUnitType.Star)});
   bar.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(ratio==100?0:100-ratio,GridUnitType.Star)});
   var track=new System.Windows.Controls.Border{Background=(Brush)FindResource("App.Brush.OutlineVariant")};System.Windows.Controls.Grid.SetColumnSpan(track,2);bar.Children.Add(track);
   var fill=new System.Windows.Controls.Border{Background=foreground,RenderTransformOrigin=new System.Windows.Point(0,0.5),RenderTransform=new ScaleTransform(0,1)};System.Windows.Controls.Grid.SetColumn(fill,0);bar.Children.Add(fill);
   bar.Loaded+=(_,_)=>((ScaleTransform)fill.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(360)));
   return bar;
  }

  private async Task ToggleMilestoneCompletionAsync(long recordId,long fieldId,DevelopmentMilestoneStageDto stage)
  {
   var completed=!stage.IsCompleted;
   var request=new UpdateDevelopmentMilestoneStageProgressRequest(stage.Owner,stage.StartDate,stage.DueDate,completed?stage.CompletedDate:null,completed,completed?false:stage.IsBlocked,stage.Remark);
   var response=await _http.PutAsJsonAsync($"api/development/records/{recordId}/milestones/{fieldId}/stages/{stage.Id}",request);
   if(!response.IsSuccessStatusCode){_toast.Error("阶段状态保存失败："+await response.Content.ReadAsStringAsync());Status.Text="阶段状态保存失败";return;}
   Status.Text=completed?"阶段已标记完成":"阶段已取消完成";
   await ReloadDevelopmentRecordAsync(recordId);
  }

  private async Task ReloadDevelopmentRecordAsync(long recordId)
  {
   await LoadProductsAsync();var row=ProductsGrid.Items.OfType<ProductRow>().FirstOrDefault(item=>item.Product.Id==recordId);if(row is not null)ProductsGrid.SelectedItem=row;
  }

  // 右键编辑阶段进度，所有改动由服务端校验并保存。
  private async Task EditMilestoneStageAsync(long recordId,long fieldId,DevelopmentMilestoneStageDto stage)
  {
   var owner=new System.Windows.Controls.ComboBox{IsEditable=true,MinHeight=44,Padding=new Thickness(12,7,12,7),Text=stage.Owner??""};
   try{owner.ItemsSource=(await _http.GetFromJsonAsync<DevelopmentStageOwnerDto[]>("api/development/stage-owners")??[]).Select(user=>user.DisplayName).Distinct().ToArray();owner.Text=stage.Owner??"";}catch(Exception ex){_toast.Error("读取负责人列表失败："+ex.Message);}
   var start=new System.Windows.Controls.DatePicker{SelectedDate=stage.StartDate is DateOnly sd?new DateTime(sd.Year,sd.Month,sd.Day):null,MinHeight=44};
   var due=new System.Windows.Controls.DatePicker{SelectedDate=stage.DueDate is DateOnly dd?new DateTime(dd.Year,dd.Month,dd.Day):null,MinHeight=44};
   var completedDate=new System.Windows.Controls.DatePicker{SelectedDate=stage.CompletedDate is DateOnly cd?new DateTime(cd.Year,cd.Month,cd.Day):null,MinHeight=44};
   var remark=new System.Windows.Controls.TextBox{Text=stage.Remark??"",MinHeight=100,MaxHeight=180,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,Padding=new Thickness(12,9,12,9)};
   var completed=new System.Windows.Controls.CheckBox{Content="标记完成",IsChecked=stage.IsCompleted,VerticalAlignment=VerticalAlignment.Center};var blocked=new System.Windows.Controls.CheckBox{Content="标记阻塞",IsChecked=stage.IsBlocked,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16,0,0,0)};
   completed.Checked+=(_,_)=>{if(!completedDate.SelectedDate.HasValue)completedDate.SelectedDate=DateTime.Today;};

   var dialog=new Window{Title="编辑开发阶段",Owner=this,Width=560,MinWidth=520,Height=560,MinHeight=460,MaxHeight=760,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.CanResize,WindowStyle=WindowStyle.None};
   System.Windows.Shell.WindowChrome.SetWindowChrome(dialog,(System.Windows.Shell.WindowChrome)FindResource("AppWindowChrome"));
   var shell=new System.Windows.Controls.Border{BorderBrush=(Brush)FindResource("App.Brush.Outline"),BorderThickness=new Thickness(1),Background=(Brush)FindResource("App.Brush.Background"),CornerRadius=new CornerRadius(12),SnapsToDevicePixels=true};
   var root=new System.Windows.Controls.Grid();
   root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=new GridLength(40)});
   root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
   root.Children.Add(new ChromeTitleBar());
   var contentGrid=new System.Windows.Controls.Grid{Margin=new Thickness(20)};
   contentGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
   contentGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=GridLength.Auto});
   var scroll=new System.Windows.Controls.ScrollViewer{VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Disabled};
   var form=new System.Windows.Controls.StackPanel();
   scroll.Content=form;System.Windows.Controls.Grid.SetRow(scroll,0);contentGrid.Children.Add(scroll);
   var footer=new System.Windows.Controls.Border{Margin=new Thickness(0,12,0,0),Padding=new Thickness(12,0,0,0),BorderBrush=(Brush)FindResource("App.Brush.OutlineVariant"),BorderThickness=new Thickness(0,1,0,0)};
   var footerDock=new System.Windows.Controls.DockPanel();
   var hint=new System.Windows.Controls.TextBlock{Text="完成后请保存",VerticalAlignment=VerticalAlignment.Center,FontSize=(double)FindResource("App.Font.B2"),Foreground=(Brush)FindResource("App.Brush.TextHint")};System.Windows.Controls.DockPanel.SetDock(hint,System.Windows.Controls.Dock.Left);footerDock.Children.Add(hint);
   var buttons=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   var cancel=new System.Windows.Controls.Button{Content="取消",IsCancel=true,Style=(Style)FindResource("TonalButton"),MinWidth=96};var save=new System.Windows.Controls.Button{Content="保存",IsDefault=true,Style=(Style)FindResource("PrimaryButton"),MinWidth=96,Margin=new Thickness(8,0,0,0)};
   buttons.Children.Add(cancel);buttons.Children.Add(save);footerDock.Children.Add(buttons);footer.Child=footerDock;System.Windows.Controls.Grid.SetRow(footer,1);contentGrid.Children.Add(footer);
   System.Windows.Controls.Grid.SetRow(contentGrid,1);root.Children.Add(contentGrid);shell.Child=root;dialog.Content=shell;

   System.Windows.Controls.Border CreateCard(string title,out System.Windows.Controls.StackPanel body)
   {
    body=new System.Windows.Controls.StackPanel();
    body.Children.Add(new System.Windows.Controls.TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=(double)FindResource("App.Font.B1"),Margin=new Thickness(0,0,0,10)});
    return new System.Windows.Controls.Border{Style=(Style)FindResource("FieldCard"),Padding=new Thickness(16),Margin=new Thickness(0,0,0,12),Child=body};
   }
   void AddLabeled(System.Windows.Controls.StackPanel parent,string label,UIElement control)
   {
    parent.Children.Add(new System.Windows.Controls.TextBlock{Text=label,FontSize=(double)FindResource("App.Font.B2"),Foreground=(Brush)FindResource("App.Brush.TextSecondary"),Margin=new Thickness(0,0,0,4)});
    if(control is FrameworkElement element)element.Margin=new Thickness(0,0,0,10);
    parent.Children.Add(control);
   }

   form.Children.Add(new System.Windows.Controls.TextBlock{Text=stage.Name,FontSize=(double)FindResource("App.Font.H1"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)});
   form.Children.Add(new System.Windows.Controls.TextBlock{Text="编辑阶段进度与状态",FontSize=(double)FindResource("App.Font.B2"),Foreground=(Brush)FindResource("App.Brush.TextHint"),Margin=new Thickness(0,0,0,16)});

   var basicCard=CreateCard("基本信息",out var basicBody);
   AddLabeled(basicBody,"负责人",owner);
   var dates=new System.Windows.Controls.Grid{Margin=new Thickness(0,0,0,4)};dates.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});dates.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   var startPanel=new System.Windows.Controls.StackPanel{Margin=new Thickness(0,0,10,0)};AddLabeled(startPanel,"开始时间",start);dates.Children.Add(startPanel);
   var duePanel=new System.Windows.Controls.StackPanel();AddLabeled(duePanel,"预计完成时间",due);System.Windows.Controls.Grid.SetColumn(duePanel,1);dates.Children.Add(duePanel);basicBody.Children.Add(dates);
   AddLabeled(basicBody,"实际完成时间",completedDate);form.Children.Add(basicCard);

   var statusCard=CreateCard("状态",out var statusBody);var flags=new System.Windows.Controls.WrapPanel();flags.Children.Add(completed);flags.Children.Add(blocked);statusBody.Children.Add(flags);form.Children.Add(statusCard);
   var remarkCard=CreateCard("备注",out var remarkBody);remarkBody.Children.Add(remark);form.Children.Add(remarkCard);

   save.Click+=async(_,_)=>
   {
    DateOnly? AsDate(DateTime? value)=>value is DateTime date?DateOnly.FromDateTime(date):null;
    var isDone=completed.IsChecked==true;var completedValue=AsDate(completedDate.SelectedDate);
    var body=new UpdateDevelopmentMilestoneStageProgressRequest(owner.Text,start.SelectedDate is DateTime s?DateOnly.FromDateTime(s):null,due.SelectedDate is DateTime d?DateOnly.FromDateTime(d):null,completedValue,isDone,blocked.IsChecked==true,remark.Text);
    var response=await _http.PutAsJsonAsync($"api/development/records/{recordId}/milestones/{fieldId}/stages/{stage.Id}",body);if(!response.IsSuccessStatusCode){_toast.Error("保存失败："+await response.Content.ReadAsStringAsync());return;}dialog.DialogResult=true;
   };
   if(dialog.ShowDialog()!=true)return;
   await ReloadDevelopmentRecordAsync(recordId);
  }

  // 属性卡片按 200 像素最小宽度自适应分列，避免宽窗口将少量字段拉成长条。
  private void PopulateDetailFields()
  {
   DetailFields.Children.Clear();DetailFields.RowDefinitions.Clear();DetailFields.ColumnDefinitions.Clear();
   var columnCount=Math.Max(1,(int)Math.Floor((Math.Max(200,DetailFields.ActualWidth)+8)/208));
   for(var column=0;column<columnCount;column++)DetailFields.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=200});
   if(_currentDetailAttributes.Count==0)return;
   var rowCount=(int)Math.Ceiling(_currentDetailAttributes.Count/(double)columnCount);
   for(var row=0;row<rowCount;row++)DetailFields.RowDefinitions.Add(new System.Windows.Controls.RowDefinition{Height=GridLength.Auto});
   for(var index=0;index<_currentDetailAttributes.Count;index++)
   {
    var field=_currentDetailAttributes[index];var row=index/columnCount;var column=index%columnCount;
    var card=new System.Windows.Controls.Border{Style=(Style)FindResource("DetailFieldCard"),Margin=new Thickness(0,0,8,8),MinHeight=68,MaxHeight=160,HorizontalAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10)};
    var content=new System.Windows.Controls.StackPanel();content.Children.Add(new System.Windows.Controls.TextBlock{Text=field.Name,FontSize=12,Margin=new Thickness(0,0,0,5),Foreground=(Brush)FindResource("App.Brush.TextSecondary")});
    var value=new SelectableDetailText{Text=EmptyValue(field.Value),VerticalAlignment=VerticalAlignment.Top,ToolTip=field.Value,MaxHeight=132};
    SelectableDetailText.Paint(value,EmptyValue(field.Value),_currentDetailSearchTerm);
    content.Children.Add(value);card.Child=content;
    System.Windows.Controls.Grid.SetRow(card,row);System.Windows.Controls.Grid.SetColumn(card,column);DetailFields.Children.Add(card);
   }
  }

  private void DetailFields_SizeChanged(object sender,SizeChangedEventArgs e)
  {
   if(!e.WidthChanged||_currentDetailAttributes.Count==0)return;
   PopulateDetailFields();
  }
 // 只强调 OE 文本中实际命中的字符，未命中时保留普通文本显示。
 private void SetOeHighlight(SelectableDetailText textBlock,string? value,string searchTerm)=>SelectableDetailText.Paint(textBlock,EmptyValue(value),searchTerm,true);
 // 与服务端紧凑 OE 检索键使用相同的分隔符规则。
 private static string CompactOe(string value)=>new(value.Normalize(NormalizationForm.FormKC).Where(c=>!IsOeSeparator(c)).Select(char.ToUpperInvariant).ToArray());
 private static bool IsOeSeparator(char value)=>char.IsWhiteSpace(value)||value is '-' or '‐' or '‑' or '‒' or '–' or '—' or '_' or '/' or '\\' or '.' or ',';
  private void ImageThumbnails_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(ImageThumbnails.SelectedItem is ImageRow row)ProductHeroImage.Source=row.Thumbnail;}
  private void DevelopmentImageThumbnails_PreviewMouseLeftButtonUp(object sender,System.Windows.Input.MouseButtonEventArgs e){if(DevelopmentImageThumbnails.SelectedItem is ImageRow row)new ImageZoomWindow(row.Thumbnail){Owner=this}.ShowDialog();}
 private async void ForceRefreshArchive_Click(object sender,RoutedEventArgs e){_page=1;if(await LoadProductsAsync(true))_toast.Success(_developmentMode?"开发档案及图片缓存已强制刷新":"产品档案及图片缓存已强制刷新");}
  private sealed record DetailFieldRow(string Name,string? Value,bool IsLong=false);
 private sealed record ImageRow(long Id,ImageSource Thumbnail);
 private async void Previous_Click(object sender,RoutedEventArgs e){if(_page>1){_page--;await LoadProductsAsync();}}
 private async void Next_Click(object sender,RoutedEventArgs e){_page++;await LoadProductsAsync();if(ProductsGrid.Items.Count==0&&_page>1){_page--;await LoadProductsAsync();}}
 private async void JumpPage_Click(object sender,RoutedEventArgs e){if(!int.TryParse(PageJumpText.Text,out var page)||page<1){_toast.Warning("页码必须是大于 0 的整数");Status.Text="页码必须是大于 0 的整数";return;}_page=page;await LoadProductsAsync();if(ProductsGrid.Items.Count==0&&_page>1){_page--;await LoadProductsAsync();}}
 private async void NewProduct_Click(object sender,RoutedEventArgs e)=>await EditProductAsync(null);
 private async void EditProduct_Click(object sender,RoutedEventArgs e){if(ProductsGrid.SelectedItem is not ProductRow row){_toast.Warning("请先选择产品");Status.Text="请先选择产品";return;}await EditProductAsync(row.Product);}
 private async void DeleteProduct_Click(object sender,RoutedEventArgs e){if(ProductsGrid.SelectedItem is not ProductRow row){_toast.Warning("请先选择档案");Status.Text="请先选择档案";return;}var product=row.Product;var title=_developmentMode?"开发档案":"产品";if(MessageBox.Show(this,$"永久删除{title}“{product.Sku}”及其图片？此操作无法撤销。",$"删除{title}",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;try{var route=_developmentMode?$"api/development/records/{product.Id}":$"api/products/{product.Id}";var response=await _http.DeleteAsync(route);if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());var result=await response.Content.ReadFromJsonAsync<ProductDeleteResult>();if(result?.CleanupWarnings is {Length:>0})_toast.Warning($"{title}已删除，部分图片清理失败",new ToastAction("查看详情",()=>Status.Text=string.Join("；",result.CleanupWarnings)));else _toast.Success($"{title}已永久删除");ProductsGrid.SelectedItem=null;await LoadProductsAsync();}catch(Exception ex){_toast.Error("删除失败："+ex.Message);}}
 private sealed record ProductDeleteResult(bool Deleted,string[] CleanupWarnings);
 private async Task EditProductAsync(ProductDto? product)
 {
  if(_developmentMode){await EditDevelopmentRecordAsync(product);return;}
  try{var brands=await _http.GetFromJsonAsync<DictionaryItemDto[]>("api/dictionaries/brands")??[];var fields=await _http.GetFromJsonAsync<ProductFieldDto[]>("api/product-fields")??[];var window=new ProductEditorWindow(product,brands,fields){Owner=this};await window.LoadExistingImagesAsync(product,_http);if(window.ShowDialog()!=true)return;using var saving=_busyOverlay.Begin("正在保存产品资料及图片…");var request=window.GetRequest();var response=product is null?await _http.PostAsJsonAsync("api/products",request):await _http.PutAsJsonAsync($"api/products/{product.Id}",request);if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());var saved=await response.Content.ReadFromJsonAsync<ProductDto>();var failures=new List<string>();if(saved is not null){foreach(var imageId in window.DeletedImageIds){using var deletion=await _http.DeleteAsync($"api/products/{saved.Id}/images/{imageId}");if(!deletion.IsSuccessStatusCode)failures.Add("图片删除："+await deletion.Content.ReadAsStringAsync());else{var cleanup=await deletion.Content.ReadFromJsonAsync<ProductDeleteResult>();if(cleanup?.CleanupWarnings is {Length:>0})failures.Add("图片清理："+string.Join("；",cleanup.CleanupWarnings));}}foreach(var path in window.ImagePaths){using var form=new MultipartFormDataContent();using var file=File.OpenRead(path);using var stream=new StreamContent(file);stream.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");form.Add(stream,"file",Path.GetFileName(path));var upload=await _http.PostAsync($"api/products/{saved.Id}/images/sku",form);if(!upload.IsSuccessStatusCode)failures.Add(Path.GetFileName(path)+"："+await upload.Content.ReadAsStringAsync());}if(!string.IsNullOrWhiteSpace(window.ImageUrlValue)){var image=await _http.PostAsJsonAsync($"api/products/{saved.Id}/image-url",new Dictionary<string,string>{["url"]=window.ImageUrlValue});if(!image.IsSuccessStatusCode)failures.Add("图片 URL："+await image.Content.ReadAsStringAsync());}}_imageCache.Clear();if(failures.Count==0)_toast.Success("产品资料已保存");else{_toast.Warning("产品资料已保存，部分图片失败",new ToastAction("查看详情",()=>Status.Text=string.Join("；",failures)));Status.Text="产品资料已保存（部分图片失败）";}await LoadProductsAsync();}catch(Exception ex){_toast.Error("保存失败："+ex.Message);}
 }
 private async Task EditDevelopmentRecordAsync(ProductDto? product)
 {
  try
  {
   var fields=await _http.GetFromJsonAsync<ProductFieldDto[]>("api/development/fields")??[];var window=new ProductEditorWindow(product,[],fields,true,_developmentSkuLabel){Owner=this};await window.LoadExistingImagesAsync(product,_http);if(window.ShowDialog()!=true)return;
   using var saving=_busyOverlay.Begin("正在保存开发档案及图片…");var request=window.GetDevelopmentRequest();var response=product is null?await _http.PostAsJsonAsync("api/development/records",request):await _http.PutAsJsonAsync($"api/development/records/{product.Id}",request);
   if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());var saved=await response.Content.ReadFromJsonAsync<DevelopmentRecordDto>()??throw new Exception("开发档案保存响应无效");var failures=new List<string>();
   foreach(var imageId in window.DeletedImageIds){var deletion=await _http.DeleteAsync($"api/development/records/{saved.Id}/images/{imageId}");if(!deletion.IsSuccessStatusCode)failures.Add("图片删除："+await deletion.Content.ReadAsStringAsync());}
   foreach(var path in window.ImagePaths){using var form=new MultipartFormDataContent();using var file=File.OpenRead(path);using var stream=new StreamContent(file);stream.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");form.Add(stream,"file",Path.GetFileName(path));var upload=await _http.PostAsync($"api/development/records/{saved.Id}/images",form);if(!upload.IsSuccessStatusCode)failures.Add(Path.GetFileName(path)+"："+await upload.Content.ReadAsStringAsync());}
   if(!string.IsNullOrWhiteSpace(window.ImageUrlValue)){var image=await _http.PostAsJsonAsync($"api/development/records/{saved.Id}/image-url",new Dictionary<string,string>{["url"]=window.ImageUrlValue});if(!image.IsSuccessStatusCode)failures.Add("图片 URL："+await image.Content.ReadAsStringAsync());}
   _imageCache.Clear();if(failures.Count==0)_toast.Success("开发档案已保存");else{_toast.Warning("开发档案已保存，部分图片失败",new ToastAction("查看详情",()=>Status.Text=string.Join("；",failures)));Status.Text="开发档案已保存（部分图片失败）";}await LoadProductsAsync();
  }
  catch(Exception ex){_toast.Error("保存失败："+ex.Message);}
 }

 private async Task LoadBatchQuerySettingsAsync(){if(!Has("batchQuery.view"))return;try{_batchSettingsLoading=true;var settings=await _http.GetFromJsonAsync<BatchQuerySettingsDto>("api/me/batch-query-settings")??new BatchQuerySettingsDto(false,95);_fuzzyMatchEnabled=settings.FuzzyMatchEnabled;_fuzzyMatchThreshold=settings.FuzzyMatchThreshold;FuzzyMatchToggle.IsChecked=_fuzzyMatchEnabled;FuzzyThresholdSlider.Value=_fuzzyMatchThreshold;FuzzyThresholdValue.Text=$"{_fuzzyMatchThreshold}%";UpdateFuzzyVisuals();}finally{_batchSettingsLoading=false;}}
 private void UpdateFuzzyVisuals(){FuzzyCapsule.SetResourceReference(BackgroundProperty,_fuzzyMatchEnabled?"App.Brush.FuzzyOn":"App.Brush.FuzzyOff");FuzzyThumb.HorizontalAlignment=_fuzzyMatchEnabled?HorizontalAlignment.Right:HorizontalAlignment.Left;}
 private void FuzzyMatchToggle_Changed(object sender,RoutedEventArgs e){if(_batchSettingsLoading)return;_fuzzyMatchEnabled=FuzzyMatchToggle.IsChecked==true;UpdateFuzzyVisuals();FuzzyThresholdPopup.IsOpen=false;ScheduleBatchSettingsSave();}
 private void FuzzyThresholdButton_Click(object sender,RoutedEventArgs e){FuzzyThresholdPopup.IsOpen=!FuzzyThresholdPopup.IsOpen;}
 private void FuzzyThresholdSlider_ValueChanged(object sender,System.Windows.RoutedPropertyChangedEventArgs<double> e){if(FuzzyThresholdValue is null)return;_fuzzyMatchThreshold=(int)Math.Round(FuzzyThresholdSlider.Value);FuzzyThresholdValue.Text=$"{_fuzzyMatchThreshold}%";if(!_batchSettingsLoading)ScheduleBatchSettingsSave();}
 private void ScheduleBatchSettingsSave(){_batchSettingsSaveDelay?.Cancel();_batchSettingsSaveDelay?.Dispose();_batchSettingsSaveDelay=new System.Threading.CancellationTokenSource();var token=_batchSettingsSaveDelay.Token;_ = Task.Run(async()=>{try{await Task.Delay(350,token);await Dispatcher.InvokeAsync(()=>{_ = SaveBatchQuerySettingsAsync();});}catch(OperationCanceledException){}});}
 private async Task SaveBatchQuerySettingsAsync(){if(_batchSettingsLoading||!Has("batchQuery.view"))return;try{var response=await _http.PutAsJsonAsync("api/me/batch-query-settings",new UpdateBatchQuerySettingsRequest(_fuzzyMatchEnabled,_fuzzyMatchThreshold));if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());BatchSummary.Text="模糊查找设置已保存";}catch(Exception ex){BatchSummary.Text="模糊查找设置保存失败："+ex.Message;}}
 private async void Batch_Click(object sender,RoutedEventArgs e)
 {
  var dialog=new OpenFileDialog{Filter="Excel 或 CSV|*.xlsx;*.csv"};if(dialog.ShowDialog()!=true)return;
  BatchPanel.Visibility=Visibility.Visible;_selectedTask=null;BatchGrid.ItemsSource=null;BatchEmptyState.Visibility=Visibility.Visible;BatchEmptyMessage.Text="正在读取文件并查询 OE…";BatchSummary.Text="正在导入并查询…";
  using var busy=_busyOverlay.Begin("正在读取文件并查询 OE…");
  try
  {
   using var form=new MultipartFormDataContent();using var file=File.OpenRead(dialog.FileName);form.Add(new StreamContent(file),"file",Path.GetFileName(dialog.FileName));form.Add(new StringContent(_fuzzyMatchEnabled.ToString(System.Globalization.CultureInfo.InvariantCulture)),"fuzzyMatchEnabled");form.Add(new StringContent(_fuzzyMatchThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture)),"fuzzyMatchThreshold");
   var response=await _http.PostAsync("api/batch-query",form);if(!response.IsSuccessStatusCode)throw new Exception(await ReadBatchErrorAsync(response));
   var task=await response.Content.ReadFromJsonAsync<BatchTaskDto>()??throw new Exception("任务响应无效");_selectedTask=task.Id;await LoadTaskAsync(task.Id);
  }
  catch(Exception ex){var error="查询失败："+ex.Message;BatchSummary.Text=error;BatchEmptyMessage.Text=error;BatchEmptyState.Visibility=Visibility.Visible;}
 }
 private async void History_Click(object sender,RoutedEventArgs e)=>await LoadHistoryAsync();
 private async Task LoadHistoryAsync()
 {
  try
  {
   var tasks=await _http.GetFromJsonAsync<BatchTaskDto[]>("api/batch-query")??[];
   if(tasks.Length==0){BatchGrid.ItemsSource=null;BatchSummary.Text="暂无历史任务";BatchEmptyMessage.Text="暂无历史查询任务";BatchEmptyState.Visibility=Visibility.Visible;return;}
   var picker=new TaskPickerWindow(tasks){Owner=this};if(picker.ShowDialog()==true&&picker.Selected is{} task){_selectedTask=task.Id;await LoadTaskAsync(task.Id);}
  }
  catch(Exception ex){var error="读取历史任务失败："+ex.Message;BatchSummary.Text=error;BatchEmptyMessage.Text=error;BatchEmptyState.Visibility=Visibility.Visible;}
 }
 private async Task LoadTaskAsync(long id)
 {
  using var busy=_busyOverlay.Begin("正在加载查询结果…");
  var detail=await _http.GetFromJsonAsync<BatchTaskDetailDto>($"api/batch-query/{id}")??throw new Exception("任务不存在");
  var rows=detail.Results.Select(x=>new BatchRow(x)).ToArray();BatchGrid.ItemsSource=rows;var task=detail.Task;
  BatchSummary.Text=$"任务 {task.Id} · {task.FileName} · {task.TotalRows} 行 · 唯一 {task.UniqueMatches} / 多个 {task.MultipleMatches} / 未匹配 {task.Unmatched} / 错误 {task.Errors}";
  BatchEmptyMessage.Text=task.TotalRows==0?"文件中没有可查询的 OE 数据。":"服务端已创建任务，但没有返回结果明细，请重新查询或查看服务端日志。";
  BatchEmptyState.Visibility=rows.Length==0?Visibility.Visible:Visibility.Collapsed;
 }
 private static async Task<string> ReadBatchErrorAsync(HttpResponseMessage response)
 {
  var body=(await response.Content.ReadAsStringAsync()).Trim();
  if(body.Length>0)return body;
  var status=$"服务端返回 HTTP {(int)response.StatusCode} ({response.ReasonPhrase})";
  return response.StatusCode switch
  {
   System.Net.HttpStatusCode.Unauthorized=>status+"，登录状态可能已失效，请重新登录。",
   System.Net.HttpStatusCode.Forbidden=>status+"，当前账号没有批量查询权限。",
   System.Net.HttpStatusCode.NotFound=>status+"，请确认客户端和服务端版本一致且 API 地址正确。",
   _=>status+"，请检查服务端日志。"
  };
 }
 private async void Export_Click(object sender,RoutedEventArgs e)
 {
  if(!Has("batchQuery.export")){BatchSummary.Text="当前账号没有导出权限";return;}
  if(_selectedTask is null){BatchSummary.Text="请先查询或从历史中选择任务";return;}
  var format=(sender as FrameworkElement)?.Tag?.ToString()=="original"?"original":"detail";
  var suffix=format=="original"?"原格式":"完整格式";
  var dialog=new SaveFileDialog{Filter="Excel 文件|*.xlsx",FileName=$"OE匹配结果-{_selectedTask}-{suffix}.xlsx"};
  if(dialog.ShowDialog()!=true)return;

  using var busy=_busyOverlay.Begin("正在整理并导出 Excel…");
  var elapsed=System.Diagnostics.Stopwatch.StartNew();
  var updateTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
  updateTimer.Tick+=(_,_)=>_busyOverlay.UpdateMessage($"导出仍在进行，已等待 {Math.Floor(elapsed.Elapsed.TotalSeconds)} 秒…图片较多或 NAS 响应较慢时会需要更久");
  updateTimer.Start();
  try
  {
   using var response=await _http.GetAsync($"api/batch-query/{_selectedTask}/export?format={format}",HttpCompletionOption.ResponseHeadersRead);
   if(!response.IsSuccessStatusCode)
   {
    var detail=await response.Content.ReadAsStringAsync();
    throw new Exception(string.IsNullOrWhiteSpace(detail)?$"服务端返回 HTTP {(int)response.StatusCode}":detail);
   }
   await using var output=File.Create(dialog.FileName);
   await response.Content.CopyToAsync(output);
   BatchSummary.Text="结果已导出："+dialog.FileName;
  }
  catch(TaskCanceledException){BatchSummary.Text="导出等待超时或连接已中断，请检查服务端及 NAS 状态后重试。";}
  catch(Exception ex){BatchSummary.Text="导出失败："+ex.Message;}
  finally{updateTimer.Stop();}
 }


 private async void BatchExportFields_Click(object sender,RoutedEventArgs e)
 {
  if(!Has("batchQuery.configureExport"))return;
  try
  {
   var settings=await _http.GetFromJsonAsync<BatchExportFieldsDto>("api/batch-query/export-fields")??throw new Exception("导出字段配置无效");
   var selected=settings.SelectedFields.ToHashSet(StringComparer.Ordinal);
   var checks=settings.AvailableFields.Select(field=>new System.Windows.Controls.CheckBox{Content=field.Name,Tag=field.Key,IsChecked=selected.Contains(field.Key),Margin=new Thickness(8,4,12,4),MinWidth=140}).ToArray();
   var list=new System.Windows.Controls.WrapPanel();foreach(var check in checks)list.Children.Add(check);
   var content=new System.Windows.Controls.DockPanel{Margin=new Thickness(18)};
   var footer=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
   System.Windows.Controls.DockPanel.SetDock(footer,System.Windows.Controls.Dock.Bottom);content.Children.Add(footer);
   var save=new System.Windows.Controls.Button{Content="保存全局设置",Padding=new Thickness(14,7,14,7),IsDefault=true};var cancel=new System.Windows.Controls.Button{Content="取消",Padding=new Thickness(14,7,14,7),Margin=new Thickness(8,0,0,0),IsCancel=true};footer.Children.Add(cancel);footer.Children.Add(save);
   var scroll=new System.Windows.Controls.ScrollViewer{VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,Content=list};content.Children.Add(scroll);
   var dialogRoot=new System.Windows.Controls.Grid();dialogRoot.Children.Add(content);var dialogBusy=new BusyOverlay();dialogRoot.Children.Add(dialogBusy);
   var dialog=new Window{Title="批量查询导出字段（全系统共享）",Owner=this,Width=600,Height=500,MinWidth=420,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=dialogRoot};
   save.Click+=async(_,_)=>{var fields=checks.Where(check=>check.IsChecked==true).Select(check=>(string)check.Tag).ToArray();if(fields.Length==0){_toast.Warning("至少选择一个候选产品字段");return;}save.IsEnabled=false;try{using var busy=dialogBusy.Begin("正在保存全局导出字段设置…");var response=await _http.PutAsJsonAsync("api/batch-query/export-fields",new UpdateBatchExportFieldsRequest(fields));if(!response.IsSuccessStatusCode)throw new Exception(await response.Content.ReadAsStringAsync());_toast.Success("全局导出字段设置已保存");dialog.DialogResult=true;}catch(Exception ex){_toast.Error("保存失败："+ex.Message);}finally{save.IsEnabled=true;}};
   dialog.ShowDialog();
  }
  catch(Exception ex){BatchSummary.Text="读取导出字段设置失败："+ex.Message;}
 }
 private async void Import_Click(object sender,RoutedEventArgs e)
 {
  var dialog=new OpenFileDialog{Filter="Excel 或 CSV|*.xlsx;*.csv"};if(dialog.ShowDialog()!=true)return;
  try
  {
   var fileName=Path.GetFileName(dialog.FileName);var bytes=await File.ReadAllBytesAsync(dialog.FileName);
   using var form=new MultipartFormDataContent();using var content=new ByteArrayContent(bytes);content.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");form.Add(content,"file",fileName);
   // 大文件解析和 NAS 图片保存耗时较长，导入请求单独延长超时。
   using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
   using var response=await _http.PostAsync("api/products/import",form,timeout.Token);
   if(!response.IsSuccessStatusCode){var detail=(await response.Content.ReadAsStringAsync()).Trim();if(string.IsNullOrWhiteSpace(detail))detail=response.ReasonPhrase??"服务端未提供错误详情";throw new InvalidOperationException($"文件“{fileName}”导入失败（HTTP {(int)response.StatusCode}）：{detail}");}
   var summary=await response.Content.ReadFromJsonAsync<ImportSummaryDto>()??new(0,0,[]);ImportSummary.Text=$"导入成功 {summary.SuccessCount} 行，失败 {summary.FailureCount} 行";ImportErrorsGrid.ItemsSource=summary.Errors;ShowImportSummary(summary);
  }
  catch(Exception ex){_toast.Error("Excel 导入失败："+ex.Message);}
 }

 // 导入后直接呈现逐行错误，避免结果落入默认隐藏的面板。
 private void ShowImportSummary(ImportSummaryDto summary)
 {
  var warnings=summary.ImageWarnings??[];var issues=summary.Errors.Select(x=>new ImportIssueRow(x.RowNumber,x.Sku,"导入失败",x.Reason)).Concat(warnings.Select(x=>new ImportIssueRow(x.RowNumber,x.Sku,"图片警告",x.Reason))).OrderBy(x=>x.RowNumber).ToArray();
  var grid=new System.Windows.Controls.DataGrid{AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,ItemsSource=issues,Margin=new Thickness(0,12,0,0)};
  var summaryText=new System.Windows.Controls.TextBlock{Text=$"导入成功 {summary.SuccessCount} 行，失败 {summary.FailureCount} 行，图片警告 {warnings.Count} 条。",FontSize=15,Margin=new Thickness(0,0,0,4)};
  var buttons=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
  if(issues.Length>0){var export=new System.Windows.Controls.Button{Content="导出明细",Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,8,0)};export.Click+=(_,_)=>ExportImportErrors(issues);buttons.Children.Add(export);}
  var close=new System.Windows.Controls.Button{Content="关闭",Padding=new Thickness(16,6,16,6),IsDefault=true};buttons.Children.Add(close);
  var layout=new System.Windows.Controls.DockPanel{Margin=new Thickness(18)};System.Windows.Controls.DockPanel.SetDock(summaryText,System.Windows.Controls.Dock.Top);layout.Children.Add(summaryText);System.Windows.Controls.DockPanel.SetDock(buttons,System.Windows.Controls.Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(grid);
  var window=new Window{Title="产品导入结果",Owner=this,Width=720,Height=460,MinWidth=560,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=layout};close.Click+=(_,_)=>window.Close();window.ShowDialog();
 }

 private void ExportImportErrors(IReadOnlyList<ImportIssueRow> issues)
 {
  var dialog=new SaveFileDialog{Filter="CSV 文件|*.csv",FileName="产品导入错误明细.csv"};if(dialog.ShowDialog()!=true)return;
  static string Escape(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
  var lines=new List<string>{"行号,SKU,类型,原因"};lines.AddRange(issues.Select(x=>$"{x.RowNumber},{Escape(x.Sku)},{Escape(x.Type)},{Escape(x.Reason)}"));
  File.WriteAllText(dialog.FileName,string.Join(Environment.NewLine,lines),new UTF8Encoding(true));
 }
 private sealed record ImportIssueRow(int RowNumber,string Sku,string Type,string Reason);

 private async void AddNumber_Click(object sender,RoutedEventArgs e)
 {
  try
  {
   using var allocationResponse=await _http.PostAsync("api/numbering/allocate",null);
   if(!allocationResponse.IsSuccessStatusCode)throw new Exception(await allocationResponse.Content.ReadAsStringAsync());
   var allocation=await allocationResponse.Content.ReadFromJsonAsync<NumberAllocationDto>()??throw new Exception("号码分配响应无效");
   var dialog=new Window{Title="新增取号记录",Owner=this,Width=460,Height=300,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.ToolWindow,Background=(Brush)FindResource("App.Brush.Background")};
   var content=new System.Windows.Controls.StackPanel{Margin=new Thickness(22)};
   content.Children.Add(new System.Windows.Controls.TextBlock{Text="单号",Margin=new Thickness(0,0,0,5)});
   var numberBox=new System.Windows.Controls.TextBox{Text=allocation.Number,IsReadOnly=true,Padding=new Thickness(9),Margin=new Thickness(0,0,0,14),FontSize=18};content.Children.Add(numberBox);
   content.Children.Add(new System.Windows.Controls.TextBlock{Text="备注",Margin=new Thickness(0,0,0,5)});
   var remarkBox=new System.Windows.Controls.TextBox{Padding=new Thickness(9),MaxLength=1000,MinHeight=42};content.Children.Add(remarkBox);
   var buttons=new System.Windows.Controls.WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
    var cancel=new System.Windows.Controls.Button{Content="取消",Padding=new Thickness(14,7,14,7),IsCancel=true};var save=new System.Windows.Controls.Button{Content="保存",Padding=new Thickness(14,7,14,7),Margin=new Thickness(8,0,0,0),IsDefault=true};var dialogBusy=new BusyOverlay();
    save.Click+=async(_,args)=>{try{save.IsEnabled=false;using var busy=dialogBusy.Begin("正在保存取号记录…");using var saved=await _http.PostAsJsonAsync("api/numbering/records",new SaveNumberRequest(allocation.Id,remarkBox.Text));if(!saved.IsSuccessStatusCode)throw new Exception(await saved.Content.ReadAsStringAsync());dialog.DialogResult=true;}catch(Exception ex){_toast.Error("保存失败："+ex.Message);}finally{save.IsEnabled=true;}};
    buttons.Children.Add(cancel);buttons.Children.Add(save);content.Children.Add(buttons);var dialogRoot=new System.Windows.Controls.Grid();dialogRoot.Children.Add(new System.Windows.Controls.Border{BorderBrush=(Brush)FindResource("App.Brush.Outline"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(1),Child=content});dialogRoot.Children.Add(dialogBusy);dialog.Content=dialogRoot;
   if(dialog.ShowDialog()==true){NumberingStatus.Text="号码已保存";_numberPage=1;await LoadNumberRecordsAsync();}else NumberingStatus.Text="号码已占用但未保存";
  }
  catch(Exception ex){NumberingStatus.Text=ex.Message;}
 }

  private async Task LoadNumberRecordsAsync(){using var busy=_busyOverlay.Begin("正在加载取号记录…");try{_loadingNumberPageSize=true;NumberPageSize.SelectedIndex=Array.IndexOf(new[]{20,50,100,200,0},_numberPageSize);_loadingNumberPageSize=false;var pageSize=_numberPageSize;var page=await _http.GetFromJsonAsync<NumberPageDto>($"api/numbering?page={_numberPage}&pageSize={pageSize}")??new(0,_numberPage,pageSize,[]);NumberingGrid.ItemsSource=page.Items;NumberPageInfo.Text=pageSize==0?$"全部 · 共 {page.Total} 条":$"第 {_numberPage} 页，共 {page.Total} 条";Status.Text=$"共 {page.Total} 条取号记录";_lastLoadedNumberPage=_numberPage;}catch(Exception ex){_loadingNumberPageSize=false;_numberPage=_lastLoadedNumberPage;NumberingStatus.Text="加载失败，已保留上次结果："+ex.Message;Status.Text="加载失败，已保留上次结果";}}
 private async void NumberPrevious_Click(object sender,RoutedEventArgs e){if(_numberPage>1){_numberPage--;await LoadNumberRecordsAsync();}}
 private async void NumberNext_Click(object sender,RoutedEventArgs e){if(_numberPageSize==0)return;_numberPage++;await LoadNumberRecordsAsync();if(NumberingGrid.Items.Count==0&&_numberPage>1){_numberPage--;await LoadNumberRecordsAsync();}}
 private async void NumberPageSize_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(_loadingNumberPageSize||NumberPageSize.SelectedItem is not System.Windows.Controls.ComboBoxItem item)return;var text=item.Content?.ToString();_numberPageSize=text=="全部"?0:int.TryParse(text,out var size)?size:20;_numberPage=1;await LoadNumberRecordsAsync();}

 // 分类档案与开发分类档案通过不同 API 读写，字段数据彼此隔离。
 private string FieldApiRoot=>_developmentCategoryMode?"api/development/fields":"api/product-fields";
 private async Task LoadDictionaryAsync()
 {
  try
  {
   var selected=(DictionaryKind.SelectedItem as ProductFieldDto)?.Id;var fields=await _http.GetFromJsonAsync<ProductFieldDto[]>(FieldApiRoot)??[];_selectedDevelopmentSkuNode=false;_selectedField=null;_fieldEditPanel.IsEnabled=false;_deleteFieldButton.IsEnabled=false;
   DictionaryKind.ItemsSource=fields.Where(field=>field.Type=="Select").ToArray();if(selected.HasValue)DictionaryKind.SelectedItem=fields.FirstOrDefault(field=>field.Id==selected.Value);if(DictionaryKind.SelectedIndex<0&&DictionaryKind.Items.Count>0)DictionaryKind.SelectedIndex=0;
   _fieldTree.Items.Clear();
   if(_developmentCategoryMode)_fieldTree.Items.Add(new System.Windows.Controls.TreeViewItem{Header=$"{_developmentSkuLabel} · 系统字段",Tag="development-sku-label"});
   foreach(var field in fields.Where(field=>field.Type!="Milestone")){var node=new System.Windows.Controls.TreeViewItem{Header=$"{field.Name} · {(field.Type=="Select"?"下拉":"文本")} · {(field.IsActive?"启用":"停用")}",Tag=field};foreach(var option in field.Options)node.Items.Add(new System.Windows.Controls.TreeViewItem{Header=$"{option.Name} · {(option.IsActive?"启用":"停用")}",Tag=new FieldOptionTag(field.Id,option)});_fieldTree.Items.Add(node);}
   var milestones=fields.Where(field=>field.Type=="Milestone").ToArray();if(milestones.Length>0){var group=new System.Windows.Controls.TreeViewItem{Header="开发阶段",IsExpanded=true,Tag="milestone-group"};foreach(var field in milestones){var node=new System.Windows.Controls.TreeViewItem{Header=$"{field.Name} · 阶段里程碑 · {(field.IsActive?"启用":"停用")}",Tag=field};var stages=await _http.GetFromJsonAsync<DevelopmentMilestoneStageTemplateDto[]>($"{FieldApiRoot}/{field.Id}/milestone-stages")??[];foreach(var stage in stages)node.Items.Add(new System.Windows.Controls.TreeViewItem{Header=$"{stage.SortOrder+1}. {stage.Name} · {(stage.IsActive?"启用":"停用")}",Tag=new MilestoneStageTag(field.Id,stage)});group.Items.Add(node);}_fieldTree.Items.Add(group);}
   DictionaryGrid.ItemsSource=fields.Where(field=>field.Type=="Select").SelectMany(field=>field.Options.Select(option=>new{字段=field.Name,选项=option.Name,状态=option.IsActive?"启用":"停用"})).ToArray();
   Status.Text=$"共 {fields.Length} 个字段 · {DictionaryGrid.Items.Count} 个选项";
  }
  catch(Exception ex){Status.Text=ex.Message;}
 }

 private void DictionaryField_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){var field=DictionaryKind.SelectedItem as ProductFieldDto;DictionaryName.IsEnabled=field?.Type=="Select";_addOptionButton.IsEnabled=DictionaryName.IsEnabled;}
 private async void AddDictionary_Click(object sender,RoutedEventArgs e){if(DictionaryKind.SelectedItem is not ProductFieldDto field||field.Type!="Select"||string.IsNullOrWhiteSpace(DictionaryName.Text)){_toast.Warning("请选择下拉字段并填写选项名称");Status.Text="请选择下拉字段并填写选项名称";return;}var response=await _http.PostAsJsonAsync($"{FieldApiRoot}/{field.Id}/options",new Dictionary<string,string>{["name"]=DictionaryName.Text.Trim()});if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}DictionaryName.Clear();_toast.Success("选项已新增");await LoadDictionaryAsync();}
 private async void LoadDictionary_Click(object sender,RoutedEventArgs e)=>await LoadDictionaryAsync();
 private async Task LoadMilestoneStagesAsync(long fieldId){try{var stages=await _http.GetFromJsonAsync<DevelopmentMilestoneStageTemplateDto[]>($"{FieldApiRoot}/{fieldId}/milestone-stages")??[];_milestoneStageRows.Children.Clear();foreach(var stage in stages.OrderBy(item=>item.SortOrder).ThenBy(item=>item.Id)){var row=new System.Windows.Controls.WrapPanel{Margin=new Thickness(0,0,0,6),VerticalAlignment=VerticalAlignment.Center};var name=new System.Windows.Controls.TextBox{Text=stage.Name,Width=240,Padding=new Thickness(7),Tag=stage.Id};row.Children.Add(new System.Windows.Controls.TextBlock{Text=$"{stage.SortOrder+1}.",Width=32,VerticalAlignment=VerticalAlignment.Center});row.Children.Add(name);var active=new System.Windows.Controls.CheckBox{Content="启用",IsChecked=stage.IsActive,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,4,0)};row.Children.Add(active);var save=new System.Windows.Controls.Button{Content="保存",Padding=new Thickness(8,5,8,5),Margin=new Thickness(3,0,0,0)};save.Click+=async(_,_)=>{var result=await _http.PutAsJsonAsync($"{FieldApiRoot}/{fieldId}/milestone-stages/{stage.Id}",new UpdateDevelopmentMilestoneStageRequest(name.Text.Trim(),stage.SortOrder,active.IsChecked==true));if(!result.IsSuccessStatusCode){Status.Text=await result.Content.ReadAsStringAsync();return;}_toast.Success("阶段模板已保存");await LoadDictionaryAsync();};row.Children.Add(save);foreach(var delta in new[]{-1,1}){var move=new System.Windows.Controls.Button{Content=delta<0?"上移":"下移",Padding=new Thickness(8,5,8,5),Margin=new Thickness(2,0,0,0)};move.Click+=async(_,_)=>{var target=stages.FirstOrDefault(item=>item.SortOrder==stage.SortOrder+delta);if(target is null)return;using var first=await _http.PutAsJsonAsync($"{FieldApiRoot}/{fieldId}/milestone-stages/{stage.Id}",new UpdateDevelopmentMilestoneStageRequest(name.Text.Trim(),target.SortOrder,active.IsChecked==true));using var second=await _http.PutAsJsonAsync($"{FieldApiRoot}/{fieldId}/milestone-stages/{target.Id}",new UpdateDevelopmentMilestoneStageRequest(target.Name,stage.SortOrder,target.IsActive));if(!first.IsSuccessStatusCode||!second.IsSuccessStatusCode){Status.Text="阶段排序保存失败";return;}await LoadDictionaryAsync();};row.Children.Add(move);}var delete=new System.Windows.Controls.Button{Content="删除",Padding=new Thickness(8,5,8,5),Margin=new Thickness(2,0,0,0)};delete.Click+=async(_,_)=>{var result=await _http.DeleteAsync($"{FieldApiRoot}/{fieldId}/milestone-stages/{stage.Id}");if(!result.IsSuccessStatusCode){Status.Text=await result.Content.ReadAsStringAsync();return;}await LoadDictionaryAsync();};row.Children.Add(delete);_milestoneStageRows.Children.Add(row);}}catch(Exception ex){Status.Text="读取阶段模板失败："+ex.Message;}}
 private async void AddMilestoneStage_Click(object sender,RoutedEventArgs e){if(_selectedField?.Type!="Milestone"||string.IsNullOrWhiteSpace(_newMilestoneStageName.Text))return;var stages=await _http.GetFromJsonAsync<DevelopmentMilestoneStageTemplateDto[]>($"{FieldApiRoot}/{_selectedField.Id}/milestone-stages")??[];var result=await _http.PostAsJsonAsync($"{FieldApiRoot}/{_selectedField.Id}/milestone-stages",new CreateDevelopmentMilestoneStageRequest(_newMilestoneStageName.Text.Trim(),stages.Length));if(!result.IsSuccessStatusCode){Status.Text=await result.Content.ReadAsStringAsync();return;}_newMilestoneStageName.Clear();_toast.Success("阶段模板已新增");await LoadDictionaryAsync();}
 private async void AddField_Click(object sender,RoutedEventArgs e){var type=(_newFieldType.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString()??"Text";if(type=="Milestone"&&!_developmentCategoryMode){Status.Text="阶段里程碑仅可在开发分类档案中创建";return;}var response=await _http.PostAsJsonAsync(FieldApiRoot,new CreateProductFieldRequest(_newFieldName.Text.Trim(),type));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_newFieldName.Clear();_toast.Success("字段已新增");await LoadDictionaryAsync();}
 private void FieldTree_SelectionChanged(object sender,System.Windows.RoutedPropertyChangedEventArgs<object> e)
 {
  if(e.NewValue is not System.Windows.Controls.TreeViewItem item)return;_selectedDevelopmentSkuNode=Equals(item.Tag,"development-sku-label");
  _selectedField=item.Tag switch{ProductFieldDto field=>field,FieldOptionTag=>((System.Windows.Controls.TreeViewItem)item.Parent).Tag as ProductFieldDto,MilestoneStageTag=>((System.Windows.Controls.TreeViewItem)item.Parent).Tag as ProductFieldDto,_=>null};_milestoneStageCard.Visibility=Visibility.Collapsed;
  if(_selectedDevelopmentSkuNode){_editFieldName.Text=_developmentSkuLabel;_editFieldActive.IsChecked=true;_editFieldActive.IsEnabled=false;_deleteFieldButton.IsEnabled=false;_fieldEditPanel.IsEnabled=Has("developmentCategoryArchive.edit");return;}
  _editFieldActive.IsEnabled=true;if(_selectedField is null){_fieldEditPanel.IsEnabled=false;_deleteFieldButton.IsEnabled=false;return;}
  _editFieldName.Text=_selectedField.Name;_editFieldActive.IsChecked=_selectedField.IsActive;_fieldEditPanel.IsEnabled=true;var delete=Has(_developmentCategoryMode?"developmentCategoryArchive.delete":"categoryArchive.delete");var deleteUsed=Has(_developmentCategoryMode?"developmentCategoryArchive.deleteUsedFields":"categoryArchive.deleteUsedFields");_deleteFieldButton.IsEnabled=_selectedField.SystemKey!="sku"&&(_isRootAdmin||delete||deleteUsed);_milestoneStageCard.Visibility=_selectedField.Type=="Milestone"?Visibility.Visible:Visibility.Collapsed;if(_selectedField.Type=="Milestone")_ = LoadMilestoneStagesAsync(_selectedField.Id);
 }
 // 开发 SKU 是系统字段，名称沿用分类档案的字段编辑控件，实际值仍保存在 ApplicationSettings。
 private async void SaveField_Click(object sender,RoutedEventArgs e)
 {
  var name=_editFieldName.Text.Trim();if(string.IsNullOrWhiteSpace(name)||name.Length>100){Status.Text="字段名称长度需为 1 到 100 个字符";return;}
  if(_selectedDevelopmentSkuNode){var labelResponse=await _http.PutAsJsonAsync("api/development/sku-label",new DevelopmentSkuLabelDto(name));if(!labelResponse.IsSuccessStatusCode){Status.Text=await labelResponse.Content.ReadAsStringAsync();return;}_developmentSkuLabel=name;DetailSkuLabel.Text=name;_toast.Success("SKU 显示名称已更新");await LoadDictionaryAsync();if(_developmentMode){await LoadListSettingsAsync(true);ApplyProductColumns();}return;}
  if(_selectedField is null)return;var response=await _http.PutAsJsonAsync($"{FieldApiRoot}/{_selectedField.Id}",new UpdateProductFieldRequest(name,_editFieldActive.IsChecked==true));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("字段已更新");_fieldEditPanel.IsEnabled=false;await LoadDictionaryAsync();
 }
 private async void DeleteField_Click(object sender,RoutedEventArgs e){if(_selectedField is null||_selectedField.SystemKey=="sku")return;var field=_selectedField;if(MessageBox.Show(this,$"将永久删除字段“{field.Name}”及所有关联档案中的值、阶段进度和下拉选项。此操作无法撤销。","第一次确认：删除字段",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;if(MessageBox.Show(this,$"再次确认删除“{field.Name}”？关联数据将一并清除。","最后确认",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;try{var response=await _http.DeleteAsync($"{FieldApiRoot}/{field.Id}");if(!response.IsSuccessStatusCode){_toast.Error("字段删除失败："+await response.Content.ReadAsStringAsync());Status.Text="字段删除失败";return;}_toast.Success($"字段“{field.Name}”及关联数据已删除");_selectedField=null;_fieldEditPanel.IsEnabled=false;_deleteFieldButton.IsEnabled=false;await LoadDictionaryAsync();}catch(Exception ex){Status.Text="字段删除结果未确认：请刷新字段列表核对后再操作。"+ex.Message;}}

 private async Task LoadUsersAsync(){try{_users=await _http.GetFromJsonAsync<UserDto[]>("api/users")??[];UsersGrid.ItemsSource=_users;if(UsersPanel.Visibility==Visibility.Visible)Status.Text=$"共 {_users.Length} 个用户";PermissionUserPicker.ItemsSource=_users;if(_users.Length>0&&PermissionUserPicker.SelectedItem is null)PermissionUserPicker.SelectedIndex=0;}catch(Exception ex){Status.Text=ex.Message;}}
  private async Task LoadRolesAsync(){_roles=await _http.GetFromJsonAsync<RoleDto[]>("api/roles")??[];RolesGrid.ItemsSource=_roles;if(RolesPanel.Visibility==Visibility.Visible)Status.Text=$"共 {_roles.Length} 个角色";_loadingRoleTargets=true;NewUserRole.ItemsSource=_roles;EditUserRole.ItemsSource=_roles;PermissionRolePicker.ItemsSource=_roles;if(NewUserRole.SelectedIndex<0&&_roles.Length>0)NewUserRole.SelectedItem=_roles.FirstOrDefault(x=>x.Name=="普通员工")??_roles[0];if(PermissionRolePicker.SelectedIndex<0&&_roles.Length>0)PermissionRolePicker.SelectedIndex=0;_loadingRoleTargets=false;LoadPermissionTarget();}
 private async void LoadUsers_Click(object sender,RoutedEventArgs e)=>await LoadUsersAsync();
 private async void AddUser_Click(object sender,RoutedEventArgs e){if(NewUserRole.SelectedItem is not RoleDto role){Status.Text="請先建立並選擇角色";return;}var response=await _http.PostAsJsonAsync("api/users",new CreateUserRequest(NewUsername.Text.Trim(),NewDisplayName.Text.Trim(),NewUserPassword.Password,role.Id));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}NewUsername.Clear();NewDisplayName.Clear();NewUserPassword.Clear();_toast.Success("用户已创建");await LoadUsersAsync();}
 private void UsersGrid_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(UsersGrid.SelectedItem is not UserDto user)return;EditUsername.Text=user.Username;EditDisplayName.Text=user.DisplayName;EditUserPassword.Clear();EditUserRole.SelectedItem=_roles.FirstOrDefault(x=>x.Id==user.RoleId);var fixedAdmin=user.Username.Equals("admin",StringComparison.OrdinalIgnoreCase);EditUsername.IsEnabled=!fixedAdmin;EditDisplayName.IsEnabled=!fixedAdmin;EditUserRole.IsEnabled=!fixedAdmin;EditUserPassword.IsEnabled=!fixedAdmin;SaveUserButton.IsEnabled=!fixedAdmin;ToggleUserButton.IsEnabled=!fixedAdmin;ToggleUserButton.Content=user.IsActive?"停用账号":"启用账号";}
 private async Task LoadOperationLogsAsync()
 {
  if(!_isAdministrator&&!Has("operationLogs.view"))return;
  try
  {
   var query=new List<string>{$"page={_operationLogsPage}",$"pageSize={_operationLogsPageSize}"};if(OperationLogFrom.SelectedDate is DateTime from)query.Add("from="+Uri.EscapeDataString(from.ToString("yyyy-MM-dd")));if(OperationLogTo.SelectedDate is DateTime to)query.Add("to="+Uri.EscapeDataString(to.ToString("yyyy-MM-dd")));if(!string.IsNullOrWhiteSpace(OperationLogUsername.Text))query.Add("username="+Uri.EscapeDataString(OperationLogUsername.Text.Trim()));if(OperationLogModule.SelectedIndex>0){var selected=(System.Windows.Controls.ComboBoxItem)OperationLogModule.SelectedItem;query.Add("module="+Uri.EscapeDataString(selected.Tag?.ToString()??selected.Content.ToString()??""));}if(OperationLogAction.SelectedIndex>0){var selected=(System.Windows.Controls.ComboBoxItem)OperationLogAction.SelectedItem;query.Add("actionType="+Uri.EscapeDataString(selected.Tag?.ToString()??selected.Content.ToString()??""));}
   var result=await _http.GetFromJsonAsync<OperationLogPageDto>("api/admin/operation-logs?"+string.Join("&",query))??new(0,_operationLogsPage,_operationLogsPageSize,[]);_operationLogsTotal=result.Total;OperationLogsGrid.ItemsSource=result.Items;var pages=result.Total==0?0:(int)Math.Ceiling(result.Total/(double)_operationLogsPageSize);OperationLogsPageInfo.Text=$"第 {_operationLogsPage} 页 / 共 {pages} 页 · 共 {result.Total} 条";Status.Text=$"共 {result.Total} 条日志";OperationLogDiffPanel.Visibility=Visibility.Collapsed;OperationLogChanges.Clear();
  }
  catch(Exception ex){Status.Text="操作日志读取失败："+ex.Message;}
 }
 private async void SearchOperationLogs_Click(object sender,RoutedEventArgs e){_operationLogsPage=1;await LoadOperationLogsAsync();}
 private async void OperationLogsPrevious_Click(object sender,RoutedEventArgs e){if(_operationLogsPage<=1)return;_operationLogsPage--;await LoadOperationLogsAsync();}
 private async void OperationLogsNext_Click(object sender,RoutedEventArgs e){var pageCount=(int)Math.Ceiling(_operationLogsTotal/(double)_operationLogsPageSize);if(_operationLogsPage>=pageCount)return;_operationLogsPage++;await LoadOperationLogsAsync();}
 private async void OperationLogsGrid_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
 {
  if(OperationLogsGrid.SelectedItem is not OperationLogRowDto row){OperationLogDiffPanel.Visibility=Visibility.Collapsed;return;}
  try{var detail=await _http.GetFromJsonAsync<OperationLogDetailDto>($"api/admin/operation-logs/{row.Id}");OperationLogChanges.Text=FormatOperationLogChanges(row,detail?.BeforeJson,detail?.AfterJson);OperationLogDiffPanel.Visibility=Visibility.Visible;}
  catch(Exception ex){OperationLogChanges.Text="读取变更内容失败，请稍后重试。";Status.Text=ex.Message;OperationLogDiffPanel.Visibility=Visibility.Visible;}
 }
 private static string FormatOperationLogChanges(OperationLogRowDto log,string? beforeJson,string? afterJson)
 {
  if(log.ActionType is "登录" or "密码修改" or "密码重置")return log.SummaryDisplay;
  var before=ReadLogValues(beforeJson);var after=ReadLogValues(afterJson);var lines=new List<string>();
  if(before is null&&after is null)return log.SummaryDisplay;
  var names=(before?.Keys.AsEnumerable()??Enumerable.Empty<string>()).Union(after?.Keys.AsEnumerable()??Enumerable.Empty<string>(),StringComparer.Ordinal).Where(key=>!IsInternalLogField(key)).Distinct(StringComparer.Ordinal);
  foreach(var key in names)
  {
   var label=TranslateLogField(key);string? oldValue=null;string? newValue=null;before?.TryGetValue(key,out oldValue);after?.TryGetValue(key,out newValue);
   if(before is null)lines.Add($"新增：{label}为“{FormatLogValue(key,newValue)}”");
   else if(after is null)lines.Add($"删除：{label}“{FormatLogValue(key,oldValue)}”");
   else if(!string.Equals(oldValue,newValue,StringComparison.Ordinal))lines.Add($"{label}：{FormatLogValue(key,oldValue)} → {FormatLogValue(key,newValue)}");
  }
  if(lines.Count==0)return log.SummaryDisplay;
  var verb=log.ActionType switch{"新增"=>"新增内容", "删除"=>"已删除内容", _=>"修改内容"};
  return $"{log.DisplayObject} · {verb}{Environment.NewLine}{string.Join(Environment.NewLine,lines.Select(line=>"• "+line))}";
 }
 private static Dictionary<string,string?>? ReadLogValues(string? json)
 {
  if(string.IsNullOrWhiteSpace(json))return null;
  try{using var document=JsonDocument.Parse(json);if(document.RootElement.ValueKind!=JsonValueKind.Object)return null;return document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,property=>property.Value.ValueKind switch{JsonValueKind.Null=>null,JsonValueKind.String=>property.Value.GetString(),JsonValueKind.True=>"true",JsonValueKind.False=>"false",_=>property.Value.ToString()},StringComparer.Ordinal);}catch{return null;}
 }
 private static bool IsInternalLogField(string key)=>key.Equals("Id",StringComparison.OrdinalIgnoreCase)||key.EndsWith("Id",StringComparison.OrdinalIgnoreCase)||key.Contains("Json",StringComparison.OrdinalIgnoreCase)&&key!="PermissionsJson"||key.Contains("Hash",StringComparison.OrdinalIgnoreCase)||key.Contains("Token",StringComparison.OrdinalIgnoreCase)||key.Contains("Password",StringComparison.OrdinalIgnoreCase)||key.Contains("Secret",StringComparison.OrdinalIgnoreCase)||key.Contains("Credential",StringComparison.OrdinalIgnoreCase)||key is "CreatedAtUtc" or "UpdatedAtUtc" or "CreatedByUsername" or "UpdatedByUsername";
 private static string TranslateLogField(string key)=>key switch
 {
  "Name"=>"名称", "Sku"=>"SKU", "Description"=>"描述", "IsActive"=>"状态", "OriginalValue"=>"原始号码", "StandardValue"=>"标准号码", "MatchKey"=>"匹配号码", "SortOrder"=>"排序", "Type"=>"字段类型", "IsPrimary"=>"主图", "Location"=>"图片位置", "OriginalName"=>"文件名", "ContentType"=>"文件类型", "FileSize"=>"文件大小", "Owner"=>"负责人", "StartDate"=>"开始日期", "DueDate"=>"预计完成日期", "CompletedDate"=>"实际完成日期", "IsCompleted"=>"完成状态", "IsBlocked"=>"阻塞状态", "Remark"=>"备注", "RoleId"=>"角色", "DisplayName"=>"显示名称", "Username"=>"用户编码", "IsAdministrator"=>"管理员", "PermissionsJson"=>"权限", "Module"=>"模块", "ActionType"=>"操作", "ObjectName"=>"对象名称", "Summary"=>"说明", _=>HumanizeLogField(key)
 };
 private static string HumanizeLogField(string value)
 {
  var result=new StringBuilder(value.Length+8);for(var index=0;index<value.Length;index++){var character=value[index];if(index>0&&char.IsUpper(character)&&!char.IsUpper(value[index-1]))result.Append(' ');result.Append(character);}return result.ToString();
 }
 private static string FormatLogValue(string key,string? value)
 {
  if(string.IsNullOrWhiteSpace(value))return "—";
  if(key=="PermissionsJson")
  {
   try{return string.Join("、",(JsonSerializer.Deserialize<string[]>(value)??[]).Select(permission=>permission switch{"operationLogs.view"=>"查看操作日志","productSearch.view"=>"产品搜索查看","productArchive.view"=>"查看产品档案","productArchive.create"=>"新增产品","productArchive.edit"=>"编辑产品","productArchive.delete"=>"删除产品","categoryArchive.view"=>"查看产品分类","developmentArchive.view"=>"查看开发档案","developmentArchive.create"=>"新增开发档案","developmentArchive.edit"=>"编辑开发档案","developmentArchive.delete"=>"删除开发档案",_=>permission}));}catch{return "权限配置已更新";}
  }
   if(value=="true")return "是";if(value=="false")return "否";
   if(key.Contains("日期",StringComparison.Ordinal)&&DateOnly.TryParse(value,out var calendarDate))return calendarDate.ToString("yyyy-MM-dd");
  return DateTimeOffset.TryParse(value,out var date)?date.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"):value;
 }
 private async void SaveUser_Click(object sender,RoutedEventArgs e){if(UsersGrid.SelectedItem is not UserDto user){_toast.Warning("请先选择用户");Status.Text="请先选择用户";return;}if(EditUserRole.SelectedItem is not RoleDto role){_toast.Warning("请选择有效角色");Status.Text="请选择有效角色";return;}var password=EditUserPassword.Password;var response=await _http.PutAsJsonAsync($"api/users/{user.Id}/profile",new UpdateUserRequest(EditUsername.Text.Trim(),EditDisplayName.Text.Trim(),string.IsNullOrWhiteSpace(password)?null:password,role.Id));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("账号信息已更新");Status.Text="用户名或密码变更后该用户需要重新登录";EditUserPassword.Clear();await LoadUsersAsync();}
 private async void ToggleUser_Click(object sender,RoutedEventArgs e){if(UsersGrid.SelectedItem is not UserDto user)return;var response=await _http.PutAsJsonAsync($"api/users/{user.Id}/status",new Dictionary<string,bool>{["isActive"]=!user.IsActive});if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("账号状态已更新");await LoadUsersAsync();}
 private void PermissionMode_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(PermissionUserPicker is null)return;var byUser=PermissionModePicker.SelectedIndex==1;PermissionUserPicker.Visibility=byUser?Visibility.Visible:Visibility.Collapsed;PermissionRolePicker.Visibility=byUser?Visibility.Collapsed:Visibility.Visible;SavePermissionsButton.Content=byUser?"保存所选用户权限":"保存所选角色权限";LoadPermissionTarget();}
 private void PermissionRole_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)=>LoadPermissionTarget();
 private void PermissionUser_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)=>LoadPermissionTarget();
 private void LoadPermissionTarget(){if(_loadingRoleTargets)return;var byUser=PermissionModePicker.SelectedIndex==1;IReadOnlyList<string>? permissions=byUser?(PermissionUserPicker.SelectedItem as UserDto)?.PersonalPermissions:(PermissionRolePicker.SelectedItem as RoleDto)?.Permissions;foreach(var check in _permissionChecks){check.Value.IsChecked=permissions?.Contains(check.Key,StringComparer.Ordinal)==true;check.Value.IsEnabled=!(byUser&&(PermissionUserPicker.SelectedItem as UserDto)?.Username.Equals("admin",StringComparison.OrdinalIgnoreCase)==true);} }
 private async void SavePermissions_Click(object sender,RoutedEventArgs e){var permissions=_permissionChecks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();HttpResponseMessage response;if(PermissionModePicker.SelectedIndex==0){if(PermissionRolePicker.SelectedItem is not RoleDto role){_toast.Warning("请先选择角色");Status.Text="请先选择角色";return;}response=await _http.PutAsJsonAsync($"api/roles/{role.Id}/permissions",new RolePermissionsRequest(permissions));}else{if(PermissionUserPicker.SelectedItem is not UserDto user){_toast.Warning("请先选择用户");Status.Text="请先选择用户";return;}response=await _http.PutAsJsonAsync($"api/users/{user.Id}/permissions",new UserPermissionsRequest(permissions));}if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("权限已保存");await LoadRolesAsync();await LoadUsersAsync();}
 private async Task ChangeMyPasswordAsync(){var dialog=new PasswordChangeWindow{Owner=this};if(dialog.ShowDialog()!=true)return;var response=await _http.PostAsJsonAsync("api/auth/change-password",new ChangePasswordRequest(dialog.Current,dialog.Next));if(response.IsSuccessStatusCode)_toast.Success("密码修改成功");else{_toast.Error(await response.Content.ReadAsStringAsync());Status.Text="密码修改失败";}}
 private async void Roles_Click(object sender,RoutedEventArgs e){ProductsPanel.Visibility=Visibility.Collapsed;DictionaryPanel.Visibility=Visibility.Collapsed;UsersPanel.Visibility=Visibility.Collapsed;PermissionsPanel.Visibility=Visibility.Collapsed;_listSettingsPanel.Visibility=Visibility.Collapsed;RolesPanel.Visibility=Visibility.Visible;PageTitle.Text="角色管理";await LoadRolesAsync();}
 private async void LoadRoles_Click(object sender,RoutedEventArgs e)=>await LoadRolesAsync();
  private async void CreateRole_Click(object sender,RoutedEventArgs e){var response=await _http.PostAsJsonAsync("api/roles",new CreateRoleRequest(RoleNameInput.Text.Trim()));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();if(response.StatusCode==System.Net.HttpStatusCode.Conflict)await LoadRolesAsync();return;}RoleNameInput.Clear();_toast.Success("角色已创建");await LoadRolesAsync();}
 private void RolesGrid_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(RolesGrid.SelectedItem is RoleDto role)EditRoleName.Text=role.Name;}
 private async void SaveRole_Click(object sender,RoutedEventArgs e){if(RolesGrid.SelectedItem is not RoleDto role)return;var response=await _http.PutAsJsonAsync($"api/roles/{role.Id}",new UpdateRoleRequest(EditRoleName.Text.Trim()));if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("角色名称已更新");await LoadRolesAsync();}
 private async void DeleteRole_Click(object sender,RoutedEventArgs e){if(RolesGrid.SelectedItem is not RoleDto role)return;if(MessageBox.Show(this,$"删除角色“{role.Name}”？","删除角色",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;var response=await _http.DeleteAsync($"api/roles/{role.Id}");if(!response.IsSuccessStatusCode){Status.Text=await response.Content.ReadAsStringAsync();return;}_toast.Success("角色已删除");await LoadRolesAsync();}

 private sealed class ProductRow
 {
  public ProductDto Product{get;}public ImageSource? Thumbnail{get;set;}public Dictionary<string,string> ColumnValues{get;}
  public ProductRow(ProductDto product,ProductListSettingsDto? settings)
  {
   Product=product;var overall=product.DevelopmentOverallProgressPercent;var values=new Dictionary<string,string>{{"sku",product.Sku},{"developmentStage",DevelopmentProgressLabel(overall)},{"name",product.Name},{"brand",product.Brand??""},{"description",product.Description??""},{"oe",string.Join(", ",product.OeNumbers)},{"customer",string.Join(", ",product.CustomerNumbers??[])},{"isActive",product.IsActive?"启用":"停用"},{"createdAt",product.CreatedAtUtc==default?"":product.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")},{"updatedAt",product.UpdatedAtUtc==default?"":product.UpdatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")},{"createdBy",product.CreatedByUsername??""},{"updatedBy",product.UpdatedByUsername??""}};
   foreach(var column in settings?.AvailableColumns.Where(column=>column.IsCustom)??[]){if(!column.Key.StartsWith("field:",StringComparison.Ordinal))continue;var fieldKey=column.Key[6..];if(product.FieldValuesById?.TryGetValue(fieldKey,out var value)==true)values[column.Key]=value;}
   ColumnValues=values;
  }
 }
 private sealed class ProductColumnValueConverter(string key):System.Windows.Data.IValueConverter{public object Convert(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)=>value is ProductRow row&&row.ColumnValues.TryGetValue(key,out var result)?result:"";public object ConvertBack(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;}
 private sealed record RememberedCredentials(string Username,string Password);
 private sealed record FieldOptionTag(long FieldId,DictionaryItemDto Option);
 private sealed record MilestoneStageTag(long FieldId,DevelopmentMilestoneStageTemplateDto Stage);
 private sealed class BatchRow(BatchResultDto row){public int RowNumber=>row.RowNumber;public string OriginalOe=>row.OriginalOe;public string StandardizedOe=>string.IsNullOrWhiteSpace(row.StandardizedOe)?"无":row.StandardizedOe;public string StatusText=>row.Status switch{"Unique"=>"唯一匹配","Multiple"=>"多个匹配","Error"=>"格式错误",_=>"未匹配"};public int MatchCount=>row.MatchCount;public string CandidateText=>string.Join("；",row.Candidates.Select(x=>string.Equals(x.Sku.Trim(),x.Name.Trim(),StringComparison.OrdinalIgnoreCase)?x.Sku:$"{x.Sku} · {x.Name}"));}
}
