using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Repository;
using Testcontainers.PostgreSql;

namespace CompanyEmployees.IntegrationTests;

/// <summary>
/// Starts a throwaway PostgreSQL container and runs the IDP, API and MVC client against it.
/// The apps reference each other by fixed URLs, so ports 5001, 5005 and 5010 must be free.
/// Requires Docker and a trusted ASP.NET Core development certificate.
/// </summary>
public sealed class AppFixture : IAsyncLifetime
{
    public const string Idp = "https://localhost:5005";
    public const string Api = "https://localhost:5001";
    public const string Client = "https://localhost:5010";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private readonly Dictionary<string, (Process Process, StringBuilder Log)> _apps = [];

    private string ApiDatabase => ConnectionString("CompanyEmployee");
    private string IdentityDatabase => ConnectionString("CompanyEmployeeOAuthIdentity");

    public async Task InitializeAsync()
    {
        var busy = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Select(e => e.Port).Intersect([5001, 5005, 5010]).ToArray();
        if (busy.Length > 0)
            throw new InvalidOperationException($"Stop the apps using port(s) {string.Join(", ", busy)} first.");

        await _postgres.StartAsync();

        var options = new DbContextOptionsBuilder<RepositoryContext>()
            .UseNpgsql(ApiDatabase, b => b.MigrationsAssembly("CompanyEmployees"))
            .Options;
        await using (var context = new RepositoryContext(options))
            await context.Database.MigrateAsync();

        await StartIdpAsync();
        await StartAsync("CompanyEmployees", Api, Api + "/api/companies");
        await StartAsync("CompanyEmployees.Client", Client, Client);
    }

    public async Task DisposeAsync()
    {
        foreach (var name in _apps.Keys.ToArray())
            Stop(name);

        await _postgres.DisposeAsync();
    }

    public async Task RestartIdpAsync()
    {
        Stop("CompanyEmployees.IDP");
        await StartIdpAsync();
    }

    public async Task RevokeAllTokensAsync()
    {
        await using var connection = new NpgsqlConnection(IdentityDatabase);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""update "OpenIddictTokens" set "Status" = 'revoked'""", connection);
        await command.ExecuteNonQueryAsync();
    }

    private Task StartIdpAsync() =>
        StartAsync("CompanyEmployees.IDP", Idp, Idp + "/.well-known/openid-configuration");

    private string ConnectionString(string database) =>
        new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = database }.ConnectionString;

    private async Task StartAsync(string project, string url, string readyUrl)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CompanyEmployees.sln")))
            root = root.Parent;

        var projectDirectory = Path.Combine(root!.FullName, project);
        // Same configuration and target framework as this test assembly.
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var assembly = Path.Combine(projectDirectory, "bin", output.Parent!.Name, output.Name, project + ".dll");

        var start = new ProcessStartInfo("dotnet", $"\"{assembly}\"")
        {
            WorkingDirectory = projectDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["ASPNETCORE_URLS"] = url;
        start.Environment["ConnectionStrings__sqlConnection"] = ApiDatabase;
        start.Environment["ConnectionStrings__identitySqlConnection"] = IdentityDatabase;

        var log = new StringBuilder();
        var process = new Process { StartInfo = start };
        DataReceivedEventHandler append = (_, e) => { lock (log) log.AppendLine(e.Data); };
        process.OutputDataReceived += append;
        process.ErrorDataReceived += append;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _apps[project] = (process, log);

        using var http = new HttpClient(Browser.CreateHandler());
        for (var attempt = 0; attempt < 120 && !process.HasExited; attempt++)
        {
            try
            {
                // Any response, including 401, means the app is listening.
                using var response = await http.GetAsync(readyUrl);
                return;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(500);
            }
        }

        lock (log)
            throw new InvalidOperationException($"{project} did not start.\n{log}");
    }

    private void Stop(string project)
    {
        if (!_apps.Remove(project, out var app))
            return;

        if (!app.Process.HasExited)
        {
            app.Process.Kill(entireProcessTree: true);
            app.Process.WaitForExit();
        }

        app.Process.Dispose();
    }
}

[CollectionDefinition("apps")]
public sealed class AppCollection : ICollectionFixture<AppFixture>;
