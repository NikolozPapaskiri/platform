using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Migrations;
using Testcontainers.PostgreSql;

namespace Platform.Ticketing.Tests.Support;

/// <summary>
/// A real PostgreSQL database with the platform's schema, filled only by the operator script, so the
/// tests exercise the way events really get in.
/// </summary>
public sealed class TicketingDatabase : IAsyncLifetime
{
    private const string Owner = "platform_owner";

    // The local owner is a superuser, which ignores row-level security. A managed server's owner is not,
    // so the script must also work, and stay inside one tenant, as a role that obeys the policies.
    private const string Operator = "operator_without_superuser";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17")
        .WithUsername(Owner)
        .WithPassword(Owner)
        .WithDatabase("platform")
        .Build();

    private NpgsqlDataSource? _superuser;
    private WebApplicationFactory<Program>? _host;

    /// <summary>The real host on this database, shared by the tests because starting one takes seconds.</summary>
    public WebApplicationFactory<Program> Host => _host ??= new WebApplicationFactory<Program>().WithWebHostBuilder(
        builder => builder.UseSetting("ConnectionStrings:Platform", AppConnectionString));

    private string AppConnectionString => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "platform_app",
        Password = "platform_app",
    }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _superuser = NpgsqlDataSource.Create(_container.GetConnectionString());
        var initScript = await File.ReadAllTextAsync(RepositoryFile("docker", "postgres", "init", "01-create-app-role.sql"));
        var init = await _container.ExecScriptAsync(initScript);
        Assert.True(init.ExitCode == 0, init.Stderr);

        await using (var context = PlatformMigrations.CreateContext(_container.GetConnectionString()))
        {
            await context.Database.MigrateAsync();
        }

        await ExecuteAsync($"CREATE ROLE {Operator} LOGIN NOSUPERUSER NOBYPASSRLS IN ROLE {Owner}");
        await _container.CopyAsync(
            await File.ReadAllBytesAsync(RepositoryFile("operator", "publish-event.sql")), "/operator/publish-event.sql");
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        if (_superuser is not null)
        {
            await _superuser.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    /// <summary>Runs operator/publish-event.sql with psql, as an operator does.</summary>
    public async Task<ExecResult> RunPublishScriptAsync(string json)
    {
        var file = $"/operator/{Guid.NewGuid():N}.json";
        await _container.CopyAsync(Encoding.UTF8.GetBytes(json), file);
        return await RunPsqlAsync("-v", "file=" + file);
    }

    /// <summary>Runs the script with these extra psql arguments, as the operator role.</summary>
    public Task<ExecResult> RunPsqlAsync(params string[] arguments) => _container.ExecAsync(
        ["psql", "-U", Operator, "-d", "platform", .. arguments, "-f", "/operator/publish-event.sql"]);

    public async Task PublishAsync(object document)
    {
        var result = await RunPublishScriptAsync(JsonSerializer.Serialize(document));
        Assert.True(result.ExitCode == 0, result.Stderr);
    }

    /// <summary>Setup and inspection as the superuser, past every policy. Never how the application connects.</summary>
    public async Task ExecuteAsync(string sql, params object[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<long> CountAsync(string sql, params object[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public static string RepositoryFile(params string[] relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Platform.slnx")))
            {
                return Path.Combine([dir.FullName, .. relative]);
            }
        }

        throw new InvalidOperationException("Platform.slnx not found above " + AppContext.BaseDirectory);
    }

    private NpgsqlCommand CreateCommand(string sql, object[] parameters)
    {
        var command = _superuser!.CreateCommand(sql);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return command;
    }
}

[CollectionDefinition(Name)]
public sealed class TicketingDatabaseCollection : ICollectionFixture<TicketingDatabase>
{
    public const string Name = "ticketing-database";
}
