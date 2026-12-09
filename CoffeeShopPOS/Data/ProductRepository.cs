using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// ADO.NET repository for Products CRUD, search, category filtering, and DataSet/DataTable binding.
/// </summary>
public sealed class ProductRepository
{
    public List<Product> GetAll(string search = "", int? categoryId = null)
    {
        var list = new List<Product>();
        const string sql = @"
            SELECT
                p.Id,
                p.Name,
                p.CategoryId,
                c.Name AS CategoryName,
                p.Description,
                p.SellingPrice,
                p.CostPrice,
                p.StockQuantity,
                p.ImagePath,
                p.IsAvailable
            FROM dbo.Products p
            INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE (@Search = N'' OR p.Name LIKE N'%' + @Search + N'%')
              AND (@CategoryId IS NULL OR p.CategoryId = @CategoryId)
            ORDER BY p.Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 120) { Value = search.Trim() });
        cmd.Parameters.Add(new SqlParameter("@CategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });

        conn.Open();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(MapProduct(reader));
        return list;
    }

    public Product? GetById(int id)
    {
        const string sql = @"
            SELECT
                p.Id,
                p.Name,
                p.CategoryId,
                c.Name AS CategoryName,
                p.Description,
                p.SellingPrice,
                p.CostPrice,
                p.StockQuantity,
                p.ImagePath,
                p.IsAvailable
            FROM dbo.Products p
            INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE p.Id = @Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = id });

        conn.Open();
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? MapProduct(reader) : null;
    }

    /// <summary>
    /// Fills a DataSet containing both Products (filtered) and Categories tables using SqlDataAdapter.
    /// Demonstrates disconnected DataSet / DataTable access for WinForms Data Binding.
    /// </summary>
    public DataSet GetProductsAndCategoriesDataSet(string search = "", int? categoryId = null)
    {
        var ds = new DataSet("CoffeeShopCatalog");

        const string productsSql = @"
            SELECT
                p.Id,
                p.Name,
                p.CategoryId,
                c.Name AS CategoryName,
                ISNULL(p.Description, N'') AS Description,
                p.SellingPrice,
                p.CostPrice,
                p.StockQuantity,
                ISNULL(p.ImagePath, N'') AS ImagePath,
                p.IsAvailable,
                CASE WHEN p.IsAvailable = 1 THEN N'Yes' ELSE N'No' END AS AvailableText
            FROM dbo.Products p
            INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE (@Search = N'' OR p.Name LIKE N'%' + @Search + N'%')
              AND (@CategoryId IS NULL OR p.CategoryId = @CategoryId)
            ORDER BY p.Id;";

        const string categoriesSql = "SELECT Id, Name FROM dbo.Categories ORDER BY Name;";

        using var conn = DatabaseConnection.CreateConnection();
        using var productsCmd = new SqlCommand(productsSql, conn);
        productsCmd.Parameters.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 120) { Value = search.Trim() });
        productsCmd.Parameters.Add(new SqlParameter("@CategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });

        using var productsAdapter = new SqlDataAdapter(productsCmd);
        productsAdapter.Fill(ds, "Products");

        using var categoriesAdapter = new SqlDataAdapter(categoriesSql, conn);
        categoriesAdapter.Fill(ds, "Categories");

        return ds;
    }

    public int GetTotalCount()
    {
        const string sql = "SELECT COUNT(*) FROM dbo.Products;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        conn.Open();
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int GetAvailableCount()
    {
        const string sql = "SELECT COUNT(*) FROM dbo.Products WHERE IsAvailable = 1;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        conn.Open();
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int Insert(Product product)
    {
        const string sql = @"
            INSERT INTO dbo.Products
                (Name, CategoryId, Description, SellingPrice, CostPrice, StockQuantity, ImagePath, IsAvailable)
            OUTPUT INSERTED.Id
            VALUES
                (@Name, @CategoryId, @Description, @SellingPrice, @CostPrice, @StockQuantity, @ImagePath, @IsAvailable);";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        BindProductParameters(cmd, product, includeId: false);

        conn.Open();
        int newId = Convert.ToInt32(cmd.ExecuteScalar());
        product.Id = newId;
        return newId;
    }

    public int Update(Product product)
    {
        const string sql = @"
            UPDATE dbo.Products
            SET Name = @Name,
                CategoryId = @CategoryId,
                Description = @Description,
                SellingPrice = @SellingPrice,
                CostPrice = @CostPrice,
                StockQuantity = @StockQuantity,
                ImagePath = @ImagePath,
                IsAvailable = @IsAvailable
            WHERE Id = @Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        BindProductParameters(cmd, product, includeId: true);

        conn.Open();
        return cmd.ExecuteNonQuery();
    }

    public int ToggleAvailability(int productId)
    {
        const string sql = @"
            UPDATE dbo.Products
            SET IsAvailable = CASE WHEN IsAvailable = 1 THEN 0 ELSE 1 END
            WHERE Id = @Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = productId });

        conn.Open();
        return cmd.ExecuteNonQuery();
    }

    public int Delete(int productId)
    {
        const string sql = "DELETE FROM dbo.Products WHERE Id = @Id;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = productId });

        conn.Open();
        return cmd.ExecuteNonQuery();
    }

    private static void BindProductParameters(SqlCommand cmd, Product p, bool includeId)
    {
        if (includeId)
            cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = p.Id });

        cmd.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 120) { Value = p.Name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@CategoryId", SqlDbType.Int) { Value = p.CategoryId });
        cmd.Parameters.Add(new SqlParameter("@Description", SqlDbType.NVarChar, 400)
        {
            Value = string.IsNullOrWhiteSpace(p.Description) ? DBNull.Value : p.Description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@SellingPrice", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = p.SellingPrice });
        cmd.Parameters.Add(new SqlParameter("@CostPrice", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = p.CostPrice });
        cmd.Parameters.Add(new SqlParameter("@StockQuantity", SqlDbType.Int) { Value = p.StockQuantity });
        cmd.Parameters.Add(new SqlParameter("@ImagePath", SqlDbType.NVarChar, 260)
        {
            Value = string.IsNullOrWhiteSpace(p.ImagePath) ? DBNull.Value : p.ImagePath.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@IsAvailable", SqlDbType.Bit) { Value = p.IsAvailable });
    }

    private static Product MapProduct(SqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.GetString(1),
        CategoryId = r.GetInt32(2),
        CategoryName = r.GetString(3),
        Description = r.IsDBNull(4) ? string.Empty : r.GetString(4),
        SellingPrice = r.GetDecimal(5),
        CostPrice = r.GetDecimal(6),
        StockQuantity = r.GetInt32(7),
        ImagePath = r.IsDBNull(8) ? string.Empty : r.GetString(8),
        IsAvailable = r.GetBoolean(9)
    };
}
