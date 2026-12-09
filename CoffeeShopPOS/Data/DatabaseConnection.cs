using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// Centralizes SQL Server connection string configuration, connection creation,
/// connectivity testing, and user-friendly SqlException error handling.
/// </summary>
public static class DatabaseConnection
{
    public const string DefaultServer = @"(localdb)\MSSQLLocalDB";
    public const string DatabaseName = "CoffeeShopPOS";

    private static string _connectionString =
        $"Server={DefaultServer};Database={DatabaseName};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5;";

    /// <summary>Gets or sets the active SQL Server connection string.</summary>
    public static string ConnectionString
    {
        get => _connectionString;
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
                _connectionString = value.Trim();
        }
    }

    /// <summary>Builds a connection string targeting the master database for DB creation.</summary>
    public static string GetMasterConnectionString()
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString)
        {
            InitialCatalog = "master"
        };
        return builder.ConnectionString;
    }

    /// <summary>Creates a new SqlConnection configured with the active connection string.</summary>
    public static SqlConnection CreateConnection() => new(ConnectionString);

    /// <summary>Attempts to open a connection and run a scalar query to verify database health.</summary>
    public static bool TestConnection(out string message)
    {
        try
        {
            using var conn = CreateConnection();
            conn.Open();
            using var cmd = new SqlCommand("SELECT @@SERVERNAME", conn);
            string server = cmd.ExecuteScalar()?.ToString() ?? DefaultServer;
            message = $"Connected successfully to '{DatabaseName}' on {server}.";
            return true;
        }
        catch (SqlException ex)
        {
            message = FormatSqlException(ex);
            return false;
        }
        catch (Exception ex)
        {
            message = $"Connection failed: {ex.Message}";
            return false;
        }
    }

    /// <summary>Translates common SQL Server error codes into clear, actionable messages.</summary>
    public static string FormatSqlException(SqlException ex)
    {
        return ex.Number switch
        {
            -1 or 2 or 53 =>
                $"Cannot reach SQL Server ({DefaultServer}). Make sure SQL Server / LocalDB is running.",
            4060 =>
                $"Database '{DatabaseName}' could not be opened. Run Database/CoffeeShopPOS_Database.sql to create it.",
            18456 =>
                "Database login failed. Check Windows Authentication or SQL credentials in the connection string.",
            2627 or 2601 =>
                "A record with the same unique key or name already exists in the database.",
            547 =>
                "This operation violates a database relationship or check constraint (for example, deleting a record referenced elsewhere or entering an out-of-range value).",
            208 =>
                "A required database table is missing. Run Database/CoffeeShopPOS_Database.sql to initialize the schema.",
            _ => $"SQL Server error (#{ex.Number}): {ex.Message}"
        };
    }

    /// <summary>Displays a friendly database error dialog to the user without crashing.</summary>
    public static void ShowError(Exception ex, string operation, IWin32Window? owner = null)
    {
        string detail = ex is SqlException sqlEx
            ? FormatSqlException(sqlEx)
            : ex.Message;

        MessageBox.Show(
            owner,
            $"Database error while {operation}:\n\n{detail}",
            "Database Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
