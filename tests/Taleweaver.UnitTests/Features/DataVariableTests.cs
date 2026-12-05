using Microsoft.Extensions.Configuration;
using Taleweaver.Api.Hosting;

namespace Taleweaver.UnitTests.Features;

/// <summary>TALEWEAVER_DATA from the repository (dotnet run): the saves go there, not to the user's folder.</summary>
public class DataVariableTests
{
    [Fact]
    public void ApplyDataVariable_Set_PutsTheSavesInIt()
    {
        var configuration = new ConfigurationManager();
        var data = Path.Combine(Path.GetTempPath(), "taleweaver-try");

        PackagedApp.ApplyDataVariable(configuration, data);

        configuration["Content:SavesPath"].Should().Be(Path.Combine(data, "saves"));
    }

    [Fact]
    public void ApplyDataVariable_SavesPathAlreadySet_KeepsIt()
    {
        var configuration = new ConfigurationManager { ["Content:SavesPath"] = "chosen" };

        PackagedApp.ApplyDataVariable(configuration, Path.GetTempPath());

        configuration["Content:SavesPath"].Should().Be("chosen");
    }

    [Fact]
    public void ApplyDataVariable_Unset_ChangesNothing()
    {
        var configuration = new ConfigurationManager();

        PackagedApp.ApplyDataVariable(configuration, null);

        configuration["Content:SavesPath"].Should().BeNull();
    }
}
