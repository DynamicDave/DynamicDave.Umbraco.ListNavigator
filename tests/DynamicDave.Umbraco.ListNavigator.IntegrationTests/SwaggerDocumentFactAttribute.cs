using Umbraco.Cms.Core.Configuration;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// A fact about the package's Swagger document. The TestSite registers that document with Swashbuckle, which only
/// Umbraco 17 ships (see tests/TestSite/TestSite.csproj), so the fact is skipped when the TestSite runs on another
/// major, e.g. with <c>-p:TestSiteUmbracoVersion=18.4.0</c>.
/// </summary>
public sealed class SwaggerDocumentFactAttribute : FactAttribute
{
    public SwaggerDocumentFactAttribute()
    {
        var major = typeof(IUmbracoVersion).Assembly.GetName().Version?.Major;
        if (major != 17)
        {
            Skip = $"The TestSite registers the Swagger document only on Umbraco 17 (Swashbuckle); this run uses Umbraco {major}.";
        }
    }
}
