using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// ADO.NET repository for reading and persisting AppSettings in SQL Server.
/// </summary>
public sealed class SettingsRepository
{
    public static AppSettings FactoryDefaults() => new()
    {
        ShopName = "Brew Haven",
        Address = "123 Coffee Street, Cityville",
        Phone = "(555) 123-4567",
        Currency = "$",
        TaxRate = 14m,
        DefaultDiscount = 0m,
        ReceiptFooter = "Thank you for visiting Brew Haven!",
        LogoPath = string.Empty
    };

    public AppSettings GetSettings()
    {
        const string sql = @"
            SELECT ShopName, Address, Phone, Currency, TaxRate, DefaultDiscount, ReceiptFooter, LogoPath
            FROM dbo.AppSettings
            WHERE Id = 1;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);

        conn.Open();
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return FactoryDefaults();

        return new AppSettings
        {
            ShopName = reader.GetString(0),
            Address = reader.GetString(1),
            Phone = reader.GetString(2),
            Currency = reader.GetString(3),
            TaxRate = reader.GetDecimal(4),
            DefaultDiscount = reader.GetDecimal(5),
            ReceiptFooter = reader.GetString(6),
            LogoPath = reader.IsDBNull(7) ? string.Empty : reader.GetString(7)
        };
    }

    public int SaveSettings(AppSettings settings)
    {
        const string sql = @"
            IF EXISTS (SELECT 1 FROM dbo.AppSettings WHERE Id = 1)
            BEGIN
                UPDATE dbo.AppSettings
                SET ShopName = @ShopName,
                    Address = @Address,
                    Phone = @Phone,
                    Currency = @Currency,
                    TaxRate = @TaxRate,
                    DefaultDiscount = @DefaultDiscount,
                    ReceiptFooter = @ReceiptFooter,
                    LogoPath = @LogoPath
                WHERE Id = 1;
            END
            ELSE
            BEGIN
                INSERT INTO dbo.AppSettings
                    (Id, ShopName, Address, Phone, Currency, TaxRate, DefaultDiscount, ReceiptFooter, LogoPath)
                VALUES
                    (1, @ShopName, @Address, @Phone, @Currency, @TaxRate, @DefaultDiscount, @ReceiptFooter, @LogoPath);
            END";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@ShopName", SqlDbType.NVarChar, 120) { Value = settings.ShopName.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Address", SqlDbType.NVarChar, 250) { Value = settings.Address.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Phone", SqlDbType.NVarChar, 40) { Value = settings.Phone.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Currency", SqlDbType.NVarChar, 10) { Value = settings.Currency.Trim() });
        cmd.Parameters.Add(new SqlParameter("@TaxRate", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = settings.TaxRate });
        cmd.Parameters.Add(new SqlParameter("@DefaultDiscount", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = settings.DefaultDiscount });
        cmd.Parameters.Add(new SqlParameter("@ReceiptFooter", SqlDbType.NVarChar, 300) { Value = settings.ReceiptFooter.Trim() });
        cmd.Parameters.Add(new SqlParameter("@LogoPath", SqlDbType.NVarChar, 260)
        {
            Value = string.IsNullOrWhiteSpace(settings.LogoPath) ? DBNull.Value : settings.LogoPath.Trim()
        });

        conn.Open();
        return cmd.ExecuteNonQuery();
    }
}
