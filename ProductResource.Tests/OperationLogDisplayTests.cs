using ProductResource.Contracts;

namespace ProductResource.Tests;

public sealed class OperationLogDisplayTests
{
    [Fact]
    public void OperationLogRow_TranslatesTechnicalModuleAndObjectNames()
    {
        var row = new OperationLogRowDto(1, DateTime.UtcNow, "cs001", "技术", "192.168.1.10",
            "开发资料", "删除", "DevelopmentFieldEntity", "22", "车型", "技术 删除了DevelopmentFieldEntity：车型");

        Assert.Equal("开发资料", row.ModuleDisplay);
        Assert.Equal("删除", row.ActionDisplay);
        Assert.Equal("开发资料字段「车型」", row.DisplayObject);
        Assert.Equal("删除了开发资料字段「车型」", row.SummaryDisplay);
    }

    [Fact]
    public void OperationLogRow_UsesPlainLanguageForAuthenticationAndPasswordEvents()
    {
        var login = new OperationLogRowDto(1, DateTime.UtcNow, "admin", "管理员", null,
            "认证", "登录", "UserEntity", "1", "admin", "内部摘要");
        var password = login with { ActionType = "密码重置" };

        Assert.Equal("账号登录", login.ModuleDisplay);
        Assert.Equal("登录成功", login.SummaryDisplay);
        Assert.Equal("重置密码", password.ActionDisplay);
        Assert.Equal("重置了账号密码", password.SummaryDisplay);
    }
}
