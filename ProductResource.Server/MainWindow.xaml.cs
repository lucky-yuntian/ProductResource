using System.IO;
using System.Text.Json;
using System.Windows;
using ProductResource.Server.Services;
using ProductResource.Contracts;
using ProductResource.Updates;

namespace ProductResource.Server;

public partial class MainWindow : Window
{
    private readonly ApiHost _host = new();
    private readonly string _configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProductResource", "server.json");
    public MainWindow()
    {
        InitializeComponent();
        UpdateIntegration.Attach(this,UpdateProtocol.ServerId);
        try { var c=JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(_configPath)); if(c is not null){SqlServer.Text=c.SqlServer;DatabaseName.Text=c.Database;DbUser.Text=c.DbUser;ListenUrl.Text=c.ListenUrl;NasPath.Text=c.NasPath; if(!string.IsNullOrEmpty(c.DbPassword)) DbPassword.Password=System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(c.DbPassword),null,System.Security.Cryptography.DataProtectionScope.CurrentUser));} } catch { }
        SqlServer.Text=string.IsNullOrWhiteSpace(SqlServer.Text)?@"localhost\SQLEXPRESS":SqlServer.Text; DatabaseName.Text=string.IsNullOrWhiteSpace(DatabaseName.Text)?"ProductResource":DatabaseName.Text; ListenUrl.Text=string.IsNullOrWhiteSpace(ListenUrl.Text)?"http://0.0.0.0:8001":ListenUrl.Text; NasPath.Text=string.IsNullOrWhiteSpace(NasPath.Text)?@"\\server\share\ProductImages":NasPath.Text;
    }
    private async void CheckUpdate_Click(object sender,RoutedEventArgs e)=>await UpdateIntegration.CheckAsync(this,UpdateProtocol.ServerId,true);
    private ServerConfig ReadConfig()=>new(SqlServer.Text.Trim(),DatabaseName.Text.Trim(),DbUser.Text.Trim(),DbPassword.Password,ListenUrl.Text.Trim(),NasPath.Text.Trim(),"admin","");
    private void SaveConfig(ServerConfig c){Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);var bytes=System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(c.DbPassword),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);File.WriteAllText(_configPath,JsonSerializer.Serialize(c with{DbPassword=Convert.ToBase64String(bytes),AdminPassword=""},new JsonSerializerOptions{WriteIndented=true}));}
    private async void Initialize_Click(object sender,RoutedEventArgs e){try{await DatabaseInitializer.InitializeAsync(ReadConfig());StatusText.Text="数据库表已就绪；初始管理员创建/校验完成。";}catch(Exception ex){StatusText.Text="初始化失败："+ex.Message;}}
    private async void ResetAdminPassword_Click(object sender,RoutedEventArgs e){try{if(AdminNewPassword.Password.Length<10)throw new InvalidOperationException("新密码至少需要 10 位");if(AdminNewPassword.Password!=AdminConfirmPassword.Password)throw new InvalidOperationException("两次输入的密码不一致");ResetAdminButton.IsEnabled=false;await DatabaseInitializer.ResetAdminPasswordAsync(ReadConfig(),AdminNewPassword.Password);AdminNewPassword.Clear();AdminConfirmPassword.Clear();StatusText.Text="admin 密码已重置。请使用新密码重新登录客户端。";}catch(Exception ex){StatusText.Text="重置失败："+ex.Message;}finally{ResetAdminButton.IsEnabled=true;}}
    private async void Start_Click(object sender,RoutedEventArgs e){var stage="数据库初始化";try{var c=ReadConfig();await DatabaseInitializer.InitializeAsync(c);SaveConfig(c);stage="API 监听";await _host.StartAsync(c);StartButton.IsEnabled=false;StopButton.IsEnabled=true;StatusText.Text=$"API 已监听：{c.ListenUrl}\n客户端请填写服务器局域网地址，例如 http://192.168.1.20:8000";}catch(Exception ex){StatusText.Text=$"启动失败（{stage}）：{ex.Message}";}}
    private async void Stop_Click(object sender,RoutedEventArgs e){await _host.StopAsync();StartButton.IsEnabled=true;StopButton.IsEnabled=false;StatusText.Text="API 已停止";}
    protected override async void OnClosed(EventArgs e){await _host.StopAsync();base.OnClosed(e);}
}
public sealed record ServerConfig(string SqlServer,string Database,string DbUser,string DbPassword,string ListenUrl,string NasPath,string AdminUser,string AdminPassword);
