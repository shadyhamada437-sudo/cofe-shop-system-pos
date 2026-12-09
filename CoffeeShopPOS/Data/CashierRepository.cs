using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// ADO.NET repository for Cashier authentication and lookup.
/// </summary>
public sealed class CashierRepository
{
    public Cashier? Authenticate(string username, string password)
    {
        const string sql = @"
            SELECT Id, Name, Username, Password, Role
            FROM dbo.Cashiers
            WHERE LOWER(Username) = LOWER(@Username) AND Password = @Password;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Username", SqlDbType.NVarChar, 60) { Value = username.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Password", SqlDbType.NVarChar, 100) { Value = password });

        conn.Open();
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new Cashier
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            Username = reader.GetString(2),
            Password = reader.GetString(3),
            Role = Enum.TryParse<CashierRole>(reader.GetString(4), out var role) ? role : CashierRole.Cashier
        };
    }

    public Cashier? GetFirstOrDefault()
    {
        const string sql = "SELECT TOP 1 Id, Name, Username, Password, Role FROM dbo.Cashiers ORDER BY Id;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);

        conn.Open();
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new Cashier
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            Username = reader.GetString(2),
            Password = reader.GetString(3),
            Role = Enum.TryParse<CashierRole>(reader.GetString(4), out var role) ? role : CashierRole.Admin
        };
    }
}
