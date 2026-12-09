using System.Data;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.Data;

/// <summary>
/// ADO.NET repository for Categories CRUD, search, and product-count checks.
/// Uses both connected (SqlDataReader / ExecuteScalar) and disconnected (SqlDataAdapter / DataTable) access.
/// </summary>
public sealed class CategoryRepository
{
    public List<Category> GetAll(string search = "")
    {
        var list = new List<Category>();
        const string sql = @"
            SELECT Id, Name, Description
            FROM dbo.Categories
            WHERE (@Search = N'' OR Name LIKE N'%' + @Search + N'%')
            ORDER BY Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 100) { Value = search.Trim() });

        conn.Open();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Category
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2)
            });
        }
        return list;
    }

    /// <summary>
    /// Fills a disconnected DataTable (with ProductCount) via SqlDataAdapter for BindingSource / DataGridView binding.
    /// </summary>
    public DataTable GetCategoriesDataTable(string search = "")
    {
        const string sql = @"
            SELECT
                c.Id,
                c.Name,
                ISNULL(c.Description, N'') AS Description,
                COUNT(p.Id) AS ProductCount
            FROM dbo.Categories c
            LEFT JOIN dbo.Products p ON p.CategoryId = c.Id
            WHERE (@Search = N'' OR c.Name LIKE N'%' + @Search + N'%')
            GROUP BY c.Id, c.Name, c.Description
            ORDER BY c.Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Search", SqlDbType.NVarChar, 100) { Value = search.Trim() });

        using var adapter = new SqlDataAdapter(cmd);
        var table = new DataTable("Categories");
        adapter.Fill(table);
        return table;
    }

    public int GetProductCount(int categoryId)
    {
        const string sql = "SELECT COUNT(*) FROM dbo.Products WHERE CategoryId = @CategoryId;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@CategoryId", SqlDbType.Int) { Value = categoryId });

        conn.Open();
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public bool NameExists(string name, int excludeId = -1)
    {
        const string sql = @"
            SELECT COUNT(*)
            FROM dbo.Categories
            WHERE LOWER(Name) = LOWER(@Name) AND Id <> @ExcludeId;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@ExcludeId", SqlDbType.Int) { Value = excludeId });

        conn.Open();
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    public int Insert(Category category)
    {
        const string sql = @"
            INSERT INTO dbo.Categories (Name, Description)
            OUTPUT INSERTED.Id
            VALUES (@Name, @Description);";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = category.Name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Description", SqlDbType.NVarChar, 300)
        {
            Value = string.IsNullOrWhiteSpace(category.Description) ? DBNull.Value : category.Description.Trim()
        });

        conn.Open();
        int newId = Convert.ToInt32(cmd.ExecuteScalar());
        category.Id = newId;
        return newId;
    }

    public int Update(Category category)
    {
        const string sql = @"
            UPDATE dbo.Categories
            SET Name = @Name,
                Description = @Description
            WHERE Id = @Id;";

        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = category.Id });
        cmd.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = category.Name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@Description", SqlDbType.NVarChar, 300)
        {
            Value = string.IsNullOrWhiteSpace(category.Description) ? DBNull.Value : category.Description.Trim()
        });

        conn.Open();
        return cmd.ExecuteNonQuery();
    }

    public int Delete(int categoryId)
    {
        const string sql = "DELETE FROM dbo.Categories WHERE Id = @Id;";
        using var conn = DatabaseConnection.CreateConnection();
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add(new SqlParameter("@Id", SqlDbType.Int) { Value = categoryId });

        conn.Open();
        return cmd.ExecuteNonQuery();
    }
}
