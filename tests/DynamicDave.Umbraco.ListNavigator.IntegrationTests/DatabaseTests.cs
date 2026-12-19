using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Infrastructure.Persistence;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>The run is on the database it asked for: SQL Server when <c>LISTNAVIGATOR_TEST_SQLSERVER</c> is set, else SQLite.</summary>
[Collection(ListSiteCollection.Name)]
public sealed class DatabaseTests(ListSiteFixture site)
{
    [Fact]
    public void Site_runs_on_the_requested_database()
    {
        var provider = site.Services.GetRequiredService<IUmbracoDatabaseFactory>().ProviderName;

        Assert.Equal(site.Site.IsSqlServer ? "Microsoft.Data.SqlClient" : "Microsoft.Data.Sqlite", provider);
    }
}
