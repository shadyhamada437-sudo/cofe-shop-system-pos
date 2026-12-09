using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// Ensures the CoffeeShopPOS SQL Server database, schema, and seed data exist on startup.
/// </summary>
public static class DatabaseInitializer
{
    private static readonly Regex GoSplitter =
        new(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Verifies that the target database and tables exist; if not, executes CoffeeShopPOS_Database.sql.
    /// </summary>
    public static bool EnsureDatabaseReady(out string statusMessage)
    {
        try
        {
            // First check if database and core table already exist.
            using (var masterConn = new SqlConnection(DatabaseConnection.GetMasterConnectionString()))
            {
                masterConn.Open();
                using var checkDbCmd = new SqlCommand(
                    "SELECT DB_ID(@DbName)", masterConn);
                checkDbCmd.Parameters.AddWithValue("@DbName", DatabaseConnection.DatabaseName);
                object? dbId = checkDbCmd.ExecuteScalar();

                if (dbId != null && dbId != DBNull.Value)
                {
                    using var appConn = DatabaseConnection.CreateConnection();
                    appConn.Open();
                    using var checkTableCmd = new SqlCommand(
                        "SELECT OBJECT_ID(N'dbo.SaleItems', N'U')", appConn);
                    object? tblId = checkTableCmd.ExecuteScalar();
                    if (tblId != null && tblId != DBNull.Value)
                    {
                        statusMessage = "Database ready.";
                        return true;
                    }
                }
            }

            // Locate CoffeeShopPOS_Database.sql and execute all GO batches.
            string? scriptPath = FindSqlScript();
            if (scriptPath == null)
            {
                statusMessage = "Database script 'Database/CoffeeShopPOS_Database.sql' was not found.";
                return false;
            }

            string sql = File.ReadAllText(scriptPath);
            string[] batches = GoSplitter.Split(sql);

            using var conn = new SqlConnection(DatabaseConnection.GetMasterConnectionString());
            conn.Open();
            foreach (string rawBatch in batches)
            {
                string batch = rawBatch.Trim();
                if (string.IsNullOrWhiteSpace(batch)) continue;
                using var cmd = new SqlCommand(batch, conn);
                cmd.CommandTimeout = 30;
                cmd.ExecuteNonQuery();
            }

            statusMessage = "Database created and seeded successfully.";
            return true;
        }
        catch (SqlException ex)
        {
            statusMessage = DatabaseConnection.FormatSqlException(ex);
            return false;
        }
        catch (Exception ex)
        {
            statusMessage = $"Failed to initialize database: {ex.Message}";
            return false;
        }
    }

    private static string? FindSqlScript()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        {
            Path.Combine(baseDir, "Database", "CoffeeShopPOS_Database.sql"),
            Path.Combine(baseDir, "..", "..", "..", "..", "Database", "CoffeeShopPOS_Database.sql"),
            Path.Combine(Directory.GetCurrentDirectory(), "Database", "CoffeeShopPOS_Database.sql"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "Database", "CoffeeShopPOS_Database.sql")
        };

        foreach (string c in candidates)
        {
            string full = Path.GetFullPath(c);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}
