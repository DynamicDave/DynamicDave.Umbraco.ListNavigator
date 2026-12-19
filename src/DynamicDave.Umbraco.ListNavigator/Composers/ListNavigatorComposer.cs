using DynamicDave.Umbraco.ListNavigator.Jump;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace DynamicDave.Umbraco.ListNavigator.Composers;

public class ListNavigatorComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddOptions<ListNavigatorOptions>().BindConfiguration(Constants.OptionsSection);
        builder.Services.AddSingleton<JumpListResolver>();
        builder.Services.AddSingleton<JumpListQuery>();
    }
}
