using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.BackgroundJobs;

namespace DynamicDave.Umbraco.ListNavigator.IntegrationTests;

/// <summary>
/// Boots the real TestSite in-process on a fresh SQLite database in a temp folder. The environment is "Testing", so the
/// TestSite's seeder (Development only) does not run; the tests create their own content.
/// </summary>
public sealed class SiteFactory : WebApplicationFactory<Program>
{
    public SiteFactory()
    {
        Folder = Path.Combine(Path.GetTempPath(), "ln-tests", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(Folder);

        // An existing WAL database avoids the installer's "database not available" retries and reader/writer lock-ups.
        using var connection = new SqliteConnection($"Data Source={SqliteFile}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL;";
        command.ExecuteNonQuery();
    }

    public string Folder { get; }

    private string SqliteFile => Path.Combine(Folder, "test.sqlite.db");

    public async Task BootAsync()
    {
        _ = Server;
        var runtime = Services.GetRequiredService<IRuntimeState>();
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (runtime.Level != RuntimeLevel.Run)
        {
            if (runtime.Level == RuntimeLevel.BootFailed)
            {
                throw new InvalidOperationException($"Umbraco boot failed: {runtime.Reason}");
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Runtime level {runtime.Level} after 3 minutes");
            }

            await Task.Delay(200);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(SiteRoot());
        builder.UseSetting("environment", "Testing");

        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings:umbracoDbDSN"] = $"Data Source={SqliteFile};Foreign Keys=True;Pooling=True",
            ["ConnectionStrings:umbracoDbDSN_ProviderName"] = "Microsoft.Data.Sqlite",
            ["Umbraco:CMS:Unattended:InstallUnattended"] = "true",
            ["Umbraco:CMS:Unattended:UnattendedUserName"] = "Test Admin",
            ["Umbraco:CMS:Unattended:UnattendedUserEmail"] = "admin@listnavigator.test",
            ["Umbraco:CMS:Unattended:UnattendedUserPassword"] = "Ln!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)),
            ["Umbraco:CMS:Runtime:Mode"] = "BackofficeDevelopment",
            ["Umbraco:CMS:Global:UseHttps"] = "false",
            // Set here so the installer does not write an Id (or the HMAC key below) into the TestSite's appsettings.json
            ["Umbraco:CMS:Global:Id"] = Guid.NewGuid().ToString(),
            ["Umbraco:CMS:Global:MainDomKeyDiscriminator"] = Path.GetFileName(Folder),
            ["Umbraco:CMS:Hosting:LocalTempStorageLocation"] = "EnvironmentTemp",
            ["Umbraco:CMS:Examine:LuceneDirectoryFactory"] = "TempFileSystemDirectoryFactory",
            ["Umbraco:CMS:Logging:Directory"] = Path.Combine(Folder, "logs"),
            ["Umbraco:CMS:Global:UmbracoMediaPhysicalRootPath"] = Path.Combine(Folder, "media"),
            ["Umbraco:CMS:Imaging:HMACSecretKey"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["Umbraco:CMS:ModelsBuilder:ModelsMode"] = "Nothing",
            // Without this Umbraco's type scan loads the xunit assemblies and fails to boot
            ["Umbraco:CMS:TypeFinder:AdditionalAssemblyExclusionEntries:0"] = "xunit.",
        };

        // UseSetting, not ConfigureAppConfiguration: Umbraco reads some settings while the host is being built
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            // Background jobs would run against the database while tests run or tear it down
            services.RemoveAll<IRecurringBackgroundJob>();
            services.RemoveAll<IDistributedBackgroundJob>();
            foreach (var descriptor in services.Where(d => d.ImplementationType == typeof(DistributedBackgroundJobHostedService)).ToList())
            {
                services.Remove(descriptor);
            }
        });
    }

    // xunit disposes the fixture asynchronously, and WebApplicationFactory.DisposeAsync does not go through Dispose(bool)
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteFolder();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            DeleteFolder();
        }
    }

    private void DeleteFolder()
    {
        SqliteConnection.ClearAllPools();

        // Umbraco's file log sink keeps the log in the folder open until the logger is closed (one site per run)
        Serilog.Log.CloseAndFlush();
        for (var attempt = 1; attempt <= 5 && Directory.Exists(Folder); attempt++)
        {
            try
            {
                Directory.Delete(Folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A file the host has just let go of can stay locked for a moment
                Thread.Sleep(200 * attempt);
            }
        }
    }

    private static string SiteRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DynamicDave.Umbraco.ListNavigator.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Solution file not found above the test output folder"), "tests", "TestSite");
    }
}
