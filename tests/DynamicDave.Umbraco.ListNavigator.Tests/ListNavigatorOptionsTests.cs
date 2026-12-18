using Microsoft.Extensions.Configuration;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class ListNavigatorOptionsTests
{
    private static ListNavigatorOptions Bind(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var options = new ListNavigatorOptions();
        configuration.GetSection(Constants.OptionsSection).Bind(options);
        return options;
    }

    [Fact]
    public void Options_bind_with_defaults()
    {
        var options = Bind([]);

        Assert.True(options.Content);
        Assert.True(options.Media);
        Assert.True(options.Members);
        Assert.True(options.Users);
        Assert.True(options.Other);
    }

    [Fact]
    public void Options_bind_from_configuration()
    {
        var options = Bind(new()
        {
            ["DynamicDave:ListNavigator:Media"] = "false",
            ["DynamicDave:ListNavigator:Other"] = "false",
        });

        Assert.True(options.Content);
        Assert.False(options.Media);
        Assert.True(options.Members);
        Assert.True(options.Users);
        Assert.False(options.Other);
    }
}
