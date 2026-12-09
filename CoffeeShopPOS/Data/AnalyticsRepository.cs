using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

public sealed record ChartPointData(string Label, decimal Value);

public sealed record RecentSaleRow(string TransactionId, DateTime SaleDateTime, int ItemCount, decimal Total, SaleStatus Status);

public sealed record TopProductRow(string Name, string Category, int QtySold, decimal Revenue);

public sealed class DashboardSummary
{
    public decimal TodaySales { get; set; }
    public int TodayTransactions { get; set; }
    public decimal AvgOrderValue { get; set; }
    public int AvailableProducts { get; set; }
    public string BestSellerName { get; set; } = "—";
    public decimal TodayDiscounts { get; set; }
    public List<ChartPointData> WeeklySales { get; set; } = new();
    public List<ChartPointData> CategorySales { get; set; } = new();
    public List<RecentSaleRow> RecentSales { get; set; } = new();
    public List<TopProductRow> BestProducts { get; set; } = new();
}

public sealed class ReportResult
{
    public decimal TotalRevenue { get; set; }
    public int TotalTransactions { get; set; }
    public decimal AvgValue { get; set; }
    public string BestSeller { get; set; } = "—";
    public DataTable Table { get; set; } = new();
}

/// <summary>
/// ADO.NET repository powering Dashboard KPIs, GDI+ charts, and all 8 Analytics reports from SQL Server.
/// </summary>
public sealed class AnalyticsRepository
{
    public DashboardSummary GetDashboardSummary()
    {
        var summary = new DashboardSummary();
        DateTime today = DateTime.Today;
        DateTime tomorrow = today.AddDays(1);
        DateTime sevenDaysAgo = today.AddDays(-6);

        using var conn = DatabaseConnection.CreateConnection();
        conn.Open();

        // 1. Today's KPIs (ExecuteReader + ExecuteScalar)
        const string todayKpiSql = @"
            SELECT
                ISNULL(SUM(Total), 0),
                COUNT(*),
                ISNULL(AVG(Total), 0),
                ISNULL(SUM(Discount), 0)
            FROM dbo.Sales
            WHERE Status = N'Completed'
              AND SaleDateTime >= @Today
              AND SaleDateTime < @Tomorrow;";

        using (var cmd = new SqlCommand(todayKpiSql, conn))
        {
            cmd.Parameters.Add(new SqlParameter("@Today", SqlDbType.DateTime2) { Value = today });
            cmd.Parameters.Add(new SqlParameter("@Tomorrow", SqlDbType.DateTime2) { Value = tomorrow });
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                summary.TodaySales = reader.GetDecimal(0);
                summary.TodayTransactions = reader.GetInt32(1);
                summary.AvgOrderValue = reader.GetDecimal(2);
                summary.TodayDiscounts = reader.GetDecimal(3);
            }
        }

        // Available products count (ExecuteScalar)
        using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.Products WHERE IsAvailable = 1;", conn))
            summary.AvailableProducts = Convert.ToInt32(cmd.ExecuteScalar());

        // Best-selling product overall (ExecuteScalar)
        const string bestSql = @"
            SELECT TOP 1 si.ProductName
            FROM dbo.SaleItems si
            INNER JOIN dbo.Sales s ON s.Id = si.SaleId
            WHERE s.Status = N'Completed'
            GROUP BY si.ProductName
            ORDER BY SUM(si.Quantity) DESC, SUM(si.LineTotal) DESC;";
        using (var cmd = new SqlCommand(bestSql, conn))
        {
            object? bestObj = cmd.ExecuteScalar();
            summary.BestSellerName = bestObj != null && bestObj != DBNull.Value ? bestObj.ToString()! : "—";
        }

        // 2. Last 7 days revenue (fill missing days with 0)
        var dayTotals = new Dictionary<DateTime, decimal>();
        const string weeklySql = @"
            SELECT CAST(SaleDateTime AS DATE) AS SaleDay, ISNULL(SUM(Total), 0)
            FROM dbo.Sales
            WHERE Status = N'Completed'
              AND SaleDateTime >= @StartDay
              AND SaleDateTime < @Tomorrow
            GROUP BY CAST(SaleDateTime AS DATE);";

        using (var cmd = new SqlCommand(weeklySql, conn))
        {
            cmd.Parameters.Add(new SqlParameter("@StartDay", SqlDbType.DateTime2) { Value = sevenDaysAgo });
            cmd.Parameters.Add(new SqlParameter("@Tomorrow", SqlDbType.DateTime2) { Value = tomorrow });
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                dayTotals[reader.GetDateTime(0).Date] = reader.GetDecimal(1);
        }

        for (int i = 0; i < 7; i++)
        {
            DateTime d = sevenDaysAgo.AddDays(i);
            decimal val = dayTotals.TryGetValue(d, out decimal v) ? v : 0m;
            summary.WeeklySales.Add(new ChartPointData(d.ToString("ddd"), val));
        }

        // 3. Sales by category
        const string catSql = @"
            SELECT c.Name, ISNULL(SUM(si.LineTotal), 0) AS Revenue
            FROM dbo.Categories c
            LEFT JOIN dbo.Products p ON p.CategoryId = c.Id
            LEFT JOIN dbo.SaleItems si ON si.ProductId = p.Id
            LEFT JOIN dbo.Sales s ON s.Id = si.SaleId AND s.Status = N'Completed'
            GROUP BY c.Id, c.Name
            ORDER BY Revenue DESC, c.Name;";

        using (var cmd = new SqlCommand(catSql, conn))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                summary.CategorySales.Add(new ChartPointData(reader.GetString(0), reader.GetDecimal(1)));
        }

        // 4. Recent 7 transactions
        const string recentSql = @"
            SELECT TOP 7
                s.TransactionId,
                s.SaleDateTime,
                ISNULL(SUM(si.Quantity), 0) AS ItemCount,
                s.Total,
                s.Status
            FROM dbo.Sales s
            LEFT JOIN dbo.SaleItems si ON si.SaleId = s.Id
            GROUP BY s.Id, s.TransactionId, s.SaleDateTime, s.Total, s.Status
            ORDER BY s.SaleDateTime DESC, s.Id DESC;";

        using (var cmd = new SqlCommand(recentSql, conn))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                summary.RecentSales.Add(new RecentSaleRow(
                    reader.GetString(0),
                    reader.GetDateTime(1),
                    reader.GetInt32(2),
                    reader.GetDecimal(3),
                    Enum.TryParse<SaleStatus>(reader.GetString(4), out var st) ? st : SaleStatus.Completed));
            }
        }

        // 5. Top 5 best-selling products
        const string topProdSql = @"
            SELECT TOP 5
                si.ProductName,
                ISNULL(c.Name, N'-') AS CategoryName,
                SUM(si.Quantity) AS QtySold,
                SUM(si.LineTotal) AS Revenue
            FROM dbo.SaleItems si
            INNER JOIN dbo.Sales s ON s.Id = si.SaleId
            LEFT JOIN dbo.Products p ON p.Id = si.ProductId
            LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE s.Status = N'Completed'
            GROUP BY si.ProductId, si.ProductName, c.Name
            ORDER BY QtySold DESC, Revenue DESC;";

        using (var cmd = new SqlCommand(topProdSql, conn))
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
            {
                summary.BestProducts.Add(new TopProductRow(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetDecimal(3)));
            }
        }

        return summary;
    }

    /// <summary>
    /// Generates KPIs and a disconnected DataTable via SqlDataAdapter for the selected report & date range.
    /// </summary>
    public ReportResult GenerateReport(DateTime fromDate, DateTime toDate, int reportIndex)
    {
        var result = new ReportResult();
        DateTime from = fromDate.Date;
        DateTime endExclusive = toDate.Date.AddDays(1);

        using var conn = DatabaseConnection.CreateConnection();
        conn.Open();

        // KPIs
        const string kpiSql = @"
            SELECT
                ISNULL(SUM(Total), 0),
                COUNT(*),
                ISNULL(AVG(Total), 0)
            FROM dbo.Sales
            WHERE Status = N'Completed'
              AND SaleDateTime >= @FromDate
              AND SaleDateTime < @EndExclusive;";

        using (var cmd = new SqlCommand(kpiSql, conn))
        {
            cmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.DateTime2) { Value = from });
            cmd.Parameters.Add(new SqlParameter("@EndExclusive", SqlDbType.DateTime2) { Value = endExclusive });
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                result.TotalRevenue = reader.GetDecimal(0);
                result.TotalTransactions = reader.GetInt32(1);
                result.AvgValue = reader.GetDecimal(2);
            }
        }

        const string bestSql = @"
            SELECT TOP 1 si.ProductName
            FROM dbo.SaleItems si
            INNER JOIN dbo.Sales s ON s.Id = si.SaleId
            WHERE s.Status = N'Completed'
              AND s.SaleDateTime >= @FromDate
              AND s.SaleDateTime < @EndExclusive
            GROUP BY si.ProductName
            ORDER BY SUM(si.Quantity) DESC, SUM(si.LineTotal) DESC;";

        using (var cmd = new SqlCommand(bestSql, conn))
        {
            cmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.DateTime2) { Value = from });
            cmd.Parameters.Add(new SqlParameter("@EndExclusive", SqlDbType.DateTime2) { Value = endExclusive });
            object? bestObj = cmd.ExecuteScalar();
            result.BestSeller = bestObj != null && bestObj != DBNull.Value ? bestObj.ToString()! : "—";
        }

        string reportSql = reportIndex switch
        {
            // Weekly Sales (ISO/Monday week start)
            1 => @"
                SELECT
                    DATEADD(DAY, -((DATEPART(WEEKDAY, s.SaleDateTime) + @@DATEFIRST - 2) % 7), CAST(s.SaleDateTime AS DATE)) AS WeekStart,
                    COUNT(*) AS Transactions,
                    SUM(s.Total) AS Revenue
                FROM dbo.Sales s
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY DATEADD(DAY, -((DATEPART(WEEKDAY, s.SaleDateTime) + @@DATEFIRST - 2) % 7), CAST(s.SaleDateTime AS DATE))
                ORDER BY WeekStart;",

            // Monthly Sales
            2 => @"
                SELECT
                    DATEFROMPARTS(YEAR(s.SaleDateTime), MONTH(s.SaleDateTime), 1) AS MonthStart,
                    COUNT(*) AS Transactions,
                    SUM(s.Total) AS Revenue
                FROM dbo.Sales s
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY DATEFROMPARTS(YEAR(s.SaleDateTime), MONTH(s.SaleDateTime), 1)
                ORDER BY MonthStart;",

            // Sales by Product
            3 => @"
                SELECT
                    si.ProductName AS [Product],
                    ISNULL(c.Name, N'Unknown') AS Category,
                    SUM(si.Quantity) AS QtySold,
                    SUM(si.LineTotal) AS Revenue
                FROM dbo.SaleItems si
                INNER JOIN dbo.Sales s ON s.Id = si.SaleId
                LEFT JOIN dbo.Products p ON p.Id = si.ProductId
                LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY si.ProductName, c.Name
                ORDER BY Revenue DESC;",

            // Sales by Category
            4 => @"
                SELECT
                    ISNULL(c.Name, N'Unknown') AS Category,
                    COUNT(DISTINCT si.ProductId) AS Products,
                    SUM(si.Quantity) AS QtySold,
                    SUM(si.LineTotal) AS Revenue
                FROM dbo.SaleItems si
                INNER JOIN dbo.Sales s ON s.Id = si.SaleId
                LEFT JOIN dbo.Products p ON p.Id = si.ProductId
                LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY c.Name
                ORDER BY Revenue DESC;",

            // Sales by Payment Method
            5 => @"
                SELECT
                    s.PaymentMethod AS Method,
                    COUNT(*) AS Transactions,
                    SUM(s.Total) AS Revenue
                FROM dbo.Sales s
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY s.PaymentMethod
                ORDER BY Revenue DESC;",

            // Best-Selling Products
            6 => @"
                SELECT TOP 10
                    si.ProductName AS [Product],
                    ISNULL(c.Name, N'Unknown') AS Category,
                    SUM(si.Quantity) AS QtySold,
                    SUM(si.LineTotal) AS Revenue
                FROM dbo.SaleItems si
                INNER JOIN dbo.Sales s ON s.Id = si.SaleId
                LEFT JOIN dbo.Products p ON p.Id = si.ProductId
                LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY si.ProductName, c.Name
                ORDER BY QtySold DESC, Revenue DESC;",

            // Cashier Summary
            7 => @"
                SELECT
                    c.Name AS Cashier,
                    COUNT(*) AS Transactions,
                    SUM(s.Total) AS Revenue,
                    AVG(s.Total) AS AvgOrder
                FROM dbo.Sales s
                INNER JOIN dbo.Cashiers c ON c.Id = s.CashierId
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY c.Name
                ORDER BY Revenue DESC;",

            // Daily Sales (default)
            _ => @"
                SELECT
                    CAST(s.SaleDateTime AS DATE) AS SaleDay,
                    COUNT(*) AS Transactions,
                    SUM(s.Total) AS Revenue
                FROM dbo.Sales s
                WHERE s.Status = N'Completed' AND s.SaleDateTime >= @FromDate AND s.SaleDateTime < @EndExclusive
                GROUP BY CAST(s.SaleDateTime AS DATE)
                ORDER BY SaleDay;"
        };

        using (var cmd = new SqlCommand(reportSql, conn))
        {
            cmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.DateTime2) { Value = from });
            cmd.Parameters.Add(new SqlParameter("@EndExclusive", SqlDbType.DateTime2) { Value = endExclusive });

            using var adapter = new SqlDataAdapter(cmd);
            var ds = new DataSet("AnalyticsReport");
            adapter.Fill(ds, "Report");
            result.Table = ds.Tables["Report"]!;
        }

        return result;
    }
}
