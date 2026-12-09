using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// ADO.NET repository for Sales & SaleItems.
/// Implements multi-step ACID transactions (BeginTransaction / Commit / Rollback),
/// combined parameterized filtering via SqlDataAdapter, and detail retrieval via SqlDataReader.
/// </summary>
public sealed class SaleRepository
{
    public string NextTransactionId()
    {
        const string sql = "SELECT ISNULL(MAX(Id), 0) + 1 FROM dbo.Sales;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        conn.Open();
        int nextId = Convert.ToInt32(cmd.ExecuteScalar());
        return $"TXN-{nextId:000}";
    }

    /// <summary>
    /// Saves a completed sale, inserts all line items, and decrements product stock
    /// inside a single atomic SQL Server transaction. Rolls back all changes if any step fails.
    /// </summary>
    public int CompleteSale(Sale sale)
    {
        using var conn = DatabaseConnection.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            const string insertSaleSql = @"
                INSERT INTO dbo.Sales
                    (TransactionId, SaleDateTime, CashierId, OrderType, Subtotal, Discount, TaxRate, Tax, Total, PaymentMethod, AmountReceived, ChangeDue, Status)
                OUTPUT INSERTED.Id
                VALUES
                    (@TransactionId, @SaleDateTime, @CashierId, @OrderType, @Subtotal, @Discount, @TaxRate, @Tax, @Total, @PaymentMethod, @AmountReceived, @ChangeDue, @Status);";

            using (var saleCmd = new SqlCommand(insertSaleSql, conn, tx))
            {
                saleCmd.Parameters.Add(new SqlParameter("@TransactionId", SqlDbType.NVarChar, 30) { Value = sale.TransactionId });
                saleCmd.Parameters.Add(new SqlParameter("@SaleDateTime", SqlDbType.DateTime2) { Value = sale.DateTime });
                saleCmd.Parameters.Add(new SqlParameter("@CashierId", SqlDbType.Int) { Value = sale.CashierId });
                saleCmd.Parameters.Add(new SqlParameter("@OrderType", SqlDbType.NVarChar, 20) { Value = sale.OrderType.ToString() });
                saleCmd.Parameters.Add(new SqlParameter("@Subtotal", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.Subtotal });
                saleCmd.Parameters.Add(new SqlParameter("@Discount", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.Discount });
                saleCmd.Parameters.Add(new SqlParameter("@TaxRate", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = sale.TaxRate });
                saleCmd.Parameters.Add(new SqlParameter("@Tax", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.Tax });
                saleCmd.Parameters.Add(new SqlParameter("@Total", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.Total });
                saleCmd.Parameters.Add(new SqlParameter("@PaymentMethod", SqlDbType.NVarChar, 20) { Value = sale.PaymentMethod.ToString() });
                saleCmd.Parameters.Add(new SqlParameter("@AmountReceived", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.AmountReceived });
                saleCmd.Parameters.Add(new SqlParameter("@ChangeDue", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = sale.ChangeDue });
                saleCmd.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 20) { Value = sale.Status.ToString() });

                sale.Id = Convert.ToInt32(saleCmd.ExecuteScalar());
            }

            const string insertItemSql = @"
                INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductName, UnitPrice, Quantity)
                VALUES (@SaleId, @ProductId, @ProductName, @UnitPrice, @Quantity);";

            const string deductStockSql = @"
                UPDATE dbo.Products
                SET StockQuantity = StockQuantity - @Qty,
                    IsAvailable = CASE WHEN StockQuantity - @Qty > 0 THEN IsAvailable ELSE 0 END
                WHERE Id = @ProductId AND StockQuantity >= @Qty;";

            foreach (var item in sale.Items)
            {
                using (var itemCmd = new SqlCommand(insertItemSql, conn, tx))
                {
                    itemCmd.Parameters.Add(new SqlParameter("@SaleId", SqlDbType.Int) { Value = sale.Id });
                    itemCmd.Parameters.Add(new SqlParameter("@ProductId", SqlDbType.Int) { Value = item.ProductId });
                    itemCmd.Parameters.Add(new SqlParameter("@ProductName", SqlDbType.NVarChar, 120) { Value = item.ProductName });
                    itemCmd.Parameters.Add(new SqlParameter("@UnitPrice", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = item.UnitPrice });
                    itemCmd.Parameters.Add(new SqlParameter("@Quantity", SqlDbType.Int) { Value = item.Quantity });
                    itemCmd.ExecuteNonQuery();
                }

                using (var stockCmd = new SqlCommand(deductStockSql, conn, tx))
                {
                    stockCmd.Parameters.Add(new SqlParameter("@ProductId", SqlDbType.Int) { Value = item.ProductId });
                    stockCmd.Parameters.Add(new SqlParameter("@Qty", SqlDbType.Int) { Value = item.Quantity });
                    int affected = stockCmd.ExecuteNonQuery();
                    if (affected == 0)
                    {
                        throw new InvalidOperationException(
                            $"Insufficient stock for '{item.ProductName}'. The entire sale transaction has been rolled back.");
                    }
                }
            }

            tx.Commit();
            return sale.Id;
        }
        catch
        {
            try { tx.Rollback(); } catch { /* Connection already closed */ }
            throw;
        }
    }

    /// <summary>
    /// Cancels a completed sale and restores product stock quantities within a single SQL transaction.
    /// </summary>
    public void CancelSaleWithStockRestore(int saleId)
    {
        using var conn = DatabaseConnection.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            const string updateStatusSql = @"
                UPDATE dbo.Sales
                SET Status = N'Cancelled'
                WHERE Id = @SaleId AND Status = N'Completed';";

            using (var cmd = new SqlCommand(updateStatusSql, conn, tx))
            {
                cmd.Parameters.Add(new SqlParameter("@SaleId", SqlDbType.Int) { Value = saleId });
                if (cmd.ExecuteNonQuery() == 0)
                    throw new InvalidOperationException("Only completed sales can be cancelled.");
            }

            var itemsToRestore = new List<(int ProductId, int Quantity)>();
            const string selectItemsSql = "SELECT ProductId, Quantity FROM dbo.SaleItems WHERE SaleId = @SaleId;";
            using (var itemsCmd = new SqlCommand(selectItemsSql, conn, tx))
            {
                itemsCmd.Parameters.Add(new SqlParameter("@SaleId", SqlDbType.Int) { Value = saleId });
                using var reader = itemsCmd.ExecuteReader();
                while (reader.Read())
                    itemsToRestore.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }

            const string restoreStockSql = @"
                UPDATE dbo.Products
                SET StockQuantity = StockQuantity + @Qty,
                    IsAvailable = 1
                WHERE Id = @ProductId;";

            foreach (var (productId, qty) in itemsToRestore)
            {
                using var stockCmd = new SqlCommand(restoreStockSql, conn, tx);
                stockCmd.Parameters.Add(new SqlParameter("@ProductId", SqlDbType.Int) { Value = productId });
                stockCmd.Parameters.Add(new SqlParameter("@Qty", SqlDbType.Int) { Value = qty });
                stockCmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
        catch
        {
            try { tx.Rollback(); } catch { /* Connection already closed */ }
            throw;
        }
    }

    /// <summary>
    /// Returns a disconnected DataTable of filtered sales using SqlDataAdapter for DataGridView / BindingSource.
    /// </summary>
    public DataTable GetSalesDataTable(
        string searchTxn,
        DateTime fromDate,
        DateTime toDate,
        string? paymentMethod,
        string? status,
        string? orderType)
    {
        const string sql = @"
            SELECT
                s.Id,
                s.TransactionId,
                s.SaleDateTime,
                c.Name AS CashierName,
                CASE WHEN s.OrderType = N'DineIn' THEN N'Dine In' ELSE N'Takeaway' END AS OrderTypeDisplay,
                s.PaymentMethod,
                s.Subtotal,
                s.Discount,
                s.Tax,
                s.Total,
                s.Status
            FROM dbo.Sales s
            INNER JOIN dbo.Cashiers c ON c.Id = s.CashierId
            WHERE (@Search = N'' OR s.TransactionId LIKE N'%' + @Search + N'%')
              AND s.SaleDateTime >= @FromDate
              AND s.SaleDateTime < @ToDateExclusive
              AND (@PaymentMethod IS NULL OR s.PaymentMethod = @PaymentMethod)
              AND (@Status IS NULL OR s.Status = @Status)
              AND (@OrderType IS NULL OR s.OrderType = @OrderType)
            ORDER BY s.SaleDateTime DESC, s.Id DESC;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 30) { Value = searchTxn.Trim() });
        cmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.DateTime2) { Value = fromDate.Date });
        cmd.Parameters.Add(new SqlParameter("@ToDateExclusive", SqlDbType.DateTime2) { Value = toDate.Date.AddDays(1) });
        cmd.Parameters.Add(new SqlParameter("@PaymentMethod", SqlDbType.NVarChar, 20) { Value = (object?)paymentMethod ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 20) { Value = (object?)status ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@OrderType", SqlDbType.NVarChar, 20) { Value = (object?)orderType ?? DBNull.Value });

        using var adapter = new SqlDataAdapter(cmd);
        var table = new DataTable("Sales");
        adapter.Fill(table);
        return table;
    }

    public List<Sale> GetAllHeaders()
    {
        var list = new List<Sale>();
        const string sql = @"
            SELECT
                s.Id, s.TransactionId, s.SaleDateTime, s.CashierId, c.Name,
                s.OrderType, s.Subtotal, s.Discount, s.TaxRate, s.Tax, s.Total,
                s.PaymentMethod, s.AmountReceived, s.ChangeDue, s.Status
            FROM dbo.Sales s
            INNER JOIN dbo.Cashiers c ON c.Id = s.CashierId
            ORDER BY s.SaleDateTime DESC, s.Id DESC;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        conn.Open();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(MapSaleHeader(reader));
        return list;
    }

    public Sale? GetByIdWithItems(int saleId)
    {
        const string saleSql = @"
            SELECT
                s.Id, s.TransactionId, s.SaleDateTime, s.CashierId, c.Name,
                s.OrderType, s.Subtotal, s.Discount, s.TaxRate, s.Tax, s.Total,
                s.PaymentMethod, s.AmountReceived, s.ChangeDue, s.Status
            FROM dbo.Sales s
            INNER JOIN dbo.Cashiers c ON c.Id = s.CashierId
            WHERE s.Id = @SaleId;

            SELECT ProductId, ProductName, UnitPrice, Quantity
            FROM dbo.SaleItems
            WHERE SaleId = @SaleId
            ORDER BY Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(saleSql, conn);
        cmd.Parameters.Add(new SqlParameter("@SaleId", SqlDbType.Int) { Value = saleId });

        conn.Open();
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        Sale sale = MapSaleHeader(reader);
        if (reader.NextResult())
        {
            while (reader.Read())
            {
                sale.Items.Add(new SaleItem
                {
                    ProductId = reader.GetInt32(0),
                    ProductName = reader.GetString(1),
                    UnitPrice = reader.GetDecimal(2),
                    Quantity = reader.GetInt32(3)
                });
            }
        }
        return sale;
    }

    private static Sale MapSaleHeader(SqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        TransactionId = r.GetString(1),
        DateTime = r.GetDateTime(2),
        CashierId = r.GetInt32(3),
        CashierName = r.GetString(4),
        OrderType = Enum.TryParse<OrderType>(r.GetString(5), out var ot) ? ot : OrderType.Takeaway,
        Subtotal = r.GetDecimal(6),
        Discount = r.GetDecimal(7),
        TaxRate = r.GetDecimal(8),
        Tax = r.GetDecimal(9),
        Total = r.GetDecimal(10),
        PaymentMethod = Enum.TryParse<PaymentMethod>(r.GetString(11), out var pm) ? pm : PaymentMethod.Cash,
        AmountReceived = r.GetDecimal(12),
        ChangeDue = r.GetDecimal(13),
        Status = Enum.TryParse<SaleStatus>(r.GetString(14), out var st) ? st : SaleStatus.Completed
    };
}
