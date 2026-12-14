// Runs a plain .sql file against the same Postgres DB the API itself connects to — a stand-in for
// `psql -f`, since psql isn't installed in this environment. Reads configuration from
// src/RealEstate.Api's own appsettings.json + appsettings.Development.json + user secrets + env
// vars (identical resolution Program.cs and `dotnet ef` already use there), so the connection
// string — including its password — never needs to be typed, echoed, or hardcoded here.
// Usage: dotnet run -- <path-to-sql-file> [environment]  (environment defaults to Development)
using Microsoft.Extensions.Configuration;
using Npgsql;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: dotnet run -- <path-to-sql-file> [environment]");
    return 1;
}

var sqlPath = Path.GetFullPath(args[0]);
if (!File.Exists(sqlPath))
{
    Console.Error.WriteLine($"File not found: {sqlPath}");
    return 1;
}

var environment = args.Length > 1 ? args[1] : "Development";
var apiProjectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "RealEstate.Api"));

var configuration = new ConfigurationBuilder()
    .SetBasePath(apiProjectDir)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{environment}.json", optional: true)
    .AddUserSecrets("realestate-api-secrets")
    .AddEnvironmentVariables()
    .Build();

var connectionString = configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("ConnectionStrings:DefaultConnection not found.");
    return 1;
}

var sql = await File.ReadAllTextAsync(sqlPath);

await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
await using var command = connection.CreateCommand();
command.CommandText = sql;
command.CommandTimeout = 300;
await command.ExecuteNonQueryAsync();

Console.WriteLine($"Applied {sqlPath} successfully.");
return 0;
