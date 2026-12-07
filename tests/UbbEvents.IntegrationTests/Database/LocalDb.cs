using Microsoft.Data.SqlClient;

namespace UbbEvents.IntegrationTests.Database;

public static class LocalDb
{
    public const string Server = "(localdb)\\MSSQLLocalDB";

    private static readonly Lazy<string?> Unavailable = new(Check);

    public static string? SkipReason => Unavailable.Value;

    public static bool IsAvailable => SkipReason is null;

    public static string Connection(string database) => $"Server={Server};Database={database};Trusted_Connection=True";

    private static string? Check()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "Wymaga SQL Server LocalDB (Windows).";
        }

        try
        {
            using var connection = new SqlConnection(Connection("master") + ";Connect Timeout=30;Pooling=False");
            connection.Open();
            return null;
        }
        catch (SqlException ex)
        {
            return $"LocalDB nie odpowiada: {ex.Message}";
        }
    }
}
