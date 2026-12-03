# ☕ Brew Haven — Coffee Shop Point of Sale (POS) System

**Course:** CS312 — Modern Development Tools  
**Deliverable:** Complete Database-Driven Application (Windows Forms + GDI+ + ADO.NET / SQL Server)  
**Platform:** C# 12 / .NET 8 Windows Forms (`net8.0-windows`) + `Microsoft.Data.SqlClient`

---

## 📖 Project Overview

**Brew Haven POS** is a full database-driven Windows desktop Point of Sale (POS) system built with **C#, .NET 8 Windows Forms, GDI+, and ADO.NET (`Microsoft.Data.SqlClient`)** connected to **SQL Server / LocalDB**.

Every screen—Authentication, Dashboard KPIs & GDI+ Charts, Point of Sale Checkout, Products & Categories Management, Sales History, Receipts, Analytics Reports, and Settings—reads from and writes persistently to the relational `CoffeeShopPOS` SQL Server database.

---

## 🗄️ Database Design & Setup

### SQL Script
The complete database creation and seed script is located at:
- [`Database/CoffeeShopPOS_Database.sql`](Database/CoffeeShopPOS_Database.sql)

### Relational Schema (6 Tables with PKs, FKs, & Constraints)
1. **`dbo.Categories`** (`Id` PK, `Name` UNIQUE, `Description`) — 7 initial coffee shop categories.
2. **`dbo.Products`** (`Id` PK, `CategoryId` FK → `Categories.Id`, `SellingPrice > 0`, `CostPrice > 0`, `StockQuantity >= 0`, `IsAvailable`) — 15 initial menu items.
3. **`dbo.Cashiers`** (`Id` PK, `Username` UNIQUE, `Password`, `Role` CHECK `Admin`/`Cashier`) — 2 default accounts.
4. **`dbo.AppSettings`** (`Id = 1` PK, `ShopName`, `Address`, `Phone`, `Currency`, `TaxRate`, `DefaultDiscount`, `ReceiptFooter`).
5. **`dbo.Sales`** (`Id` PK, `TransactionId` UNIQUE, `CashierId` FK → `Cashiers.Id`, `OrderType`, `Subtotal`, `Discount`, `TaxRate`, `Tax`, `Total`, `PaymentMethod`, `AmountReceived`, `ChangeDue`, `Status`).
6. **`dbo.SaleItems`** (`Id` PK, `SaleId` FK → `Sales.Id` ON DELETE CASCADE, `ProductId` FK → `Products.Id`, `UnitPrice`, `Quantity > 0`, `LineTotal` PERSISTED).

### Automatic & Manual Database Initialization
- **Connection String** (configured in `Data/DatabaseConnection.cs`):
  ```text
  Server=(localdb)\MSSQLLocalDB;Database=CoffeeShopPOS;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5;
  ```
- **Auto-Setup on First Run:** On startup, `DatabaseInitializer.EnsureDatabaseReady()` checks whether the `CoffeeShopPOS` database and tables exist on `(localdb)\MSSQLLocalDB`. If not, it automatically executes `Database/CoffeeShopPOS_Database.sql` to create and seed the database.
- **Manual Setup (Optional):** You can also execute `Database/CoffeeShopPOS_Database.sql` manually in **SQL Server Management Studio (SSMS)** or via `sqlcmd`:
  ```powershell
  sqlcmd -S "(localdb)\MSSQLLocalDB" -E -i "Database\CoffeeShopPOS_Database.sql"
  ```

---

## 🚀 Setup & Run Instructions

### Prerequisites
- **Operating System:** Windows 10 / 11
- **SDK:** [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Database:** SQL Server LocalDB (`MSSQLLocalDB`, included with Visual Studio) or SQL Server Express
- **IDE:** Visual Studio 2022 (with **.NET Desktop Development** workload)

### Run from Visual Studio 2022
1. Open `CoffeeShopPOS.sln` in **Visual Studio 2022**.
2. Wait for NuGet packages (`Microsoft.Data.SqlClient`) to restore automatically.
3. Press **F5** (Start Debugging) or **Ctrl+F5**.

### Run from Command Line
```powershell
dotnet build CoffeeShopPOS.sln
dotnet run --project CoffeeShopPOS\CoffeeShopPOS.csproj
```

---

## 🔐 Default Login Credentials (from `dbo.Cashiers`)

| Role | Username | Password |
| :--- | :--- | :--- |
| **Admin** | `admin` | `admin123` |
| **Cashier** | `cashier` | `pass123` |

---

## 📂 Project Structure

```text
CoffeeShopPOS.sln
README.md
CoffeeShopPOS_Complete_Project_Documentation_EN.pdf
├── Database/
│   └── CoffeeShopPOS_Database.sql    # Relational schema (PK/FK/CHECK) + initial seed data
└── CoffeeShopPOS/
    ├── CoffeeShopPOS.csproj          # .NET 8 WinForms + Microsoft.Data.SqlClient 5.2.2
    ├── Program.cs                    # Startup DB initialization + LoginForm entry point
    ├── Data/                         # ADO.NET Database Layer
    │   ├── DatabaseConnection.cs     # SqlConnection factory, connection test & SqlException handler
    │   ├── DatabaseInitializer.cs    # Automatic schema & seed execution on first run
    │   ├── CategoryRepository.cs     # Connected SqlDataReader, ExecuteScalar & DataTable CRUD
    │   ├── ProductRepository.cs      # Parameterized CRUD, search/filter & DataSet/SqlDataAdapter
    │   ├── SaleRepository.cs         # Atomic SqlTransaction (Commit/Rollback) + combined filters
    │   ├── AnalyticsRepository.cs    # SQL aggregations & DataSet/DataTable report queries
    │   ├── CashierRepository.cs      # Parameterized login authentication
    │   └── SettingsRepository.cs     # Persistent shop/tax/currency configuration
    ├── Models/                       # Domain models & enums
    ├── Helpers/                      # ThemeManager, UIHelper, ValidationHelper, AppSession
    ├── Forms/                        # LoginForm (+ Designer) & MainForm (+ Designer/resx)
    ├── UserControls/                 # 8 DB-connected screens (+ .Designer.cs files)
    └── Dialogs/                      # 4 modal dialogs (+ .Designer.cs files)
```

---

## ✅ Implemented ADO.NET & Database Features

- **Connected Data Access (`SqlConnection`, `SqlCommand`, `SqlDataReader`, `ExecuteScalar`, `ExecuteNonQuery`):** Used across login authentication, scalar counts/totals, product lookup by PK, and CRUD inserts/updates/deletes with explicit `DBNull.Value` handling and `using` disposal.
- **Disconnected Data Access (`DataTable`, `DataSet`, `SqlDataAdapter.Fill`):** Used in `ProductRepository.GetProductsAndCategoriesDataSet()`, `CategoryRepository.GetCategoriesDataTable()`, `SaleRepository.GetSalesDataTable()`, and `AnalyticsRepository.GenerateReport()`.
- **WinForms Data Binding (`BindingSource` + `DataGridView`):** `ProductsControl`, `CategoriesControl`, `SalesControl`, and `AnalyticsControl` bind their `DataGridView` controls through `BindingSource` to database-filled `DataTable` objects and rebind immediately after every Insert/Update/Delete.
- **Parameterized SQL Commands:** All user inputs (`@Name`, `@CategoryId`, `@Search`, `@FromDate`, `@ToDate`, `@Status`, etc.) use typed `SqlParameter` objects without string concatenation.
- **Database Transactions (`BeginTransaction`, `Commit`, `Rollback`):**
  - `SaleRepository.CompleteSale(sale)` atomically inserts into `dbo.Sales`, inserts all `dbo.SaleItems`, and deducts `dbo.Products.StockQuantity`. If any item lacks sufficient stock or any SQL error occurs, the entire transaction rolls back cleanly.
  - `SaleRepository.CancelSaleWithStockRestore(saleId)` atomically marks a completed sale as `Cancelled` and restores the sold quantities back into `dbo.Products` inside a single SQL transaction.
- **Database Exception Handling & Validation:** Client-side checks in `ValidationHelper` plus centralized `try / catch (SqlException)` handling in `DatabaseConnection.FormatSqlException` covering connection errors, duplicate keys (`2627`/`2601`), foreign key/check constraint violations (`547`), and missing objects (`208`).
- **Live Reports & GDI+ Charts:** `DashboardControl` and `AnalyticsControl` (8 report types + CSV export) compute all KPIs, tables, and GDI+ charts directly from SQL Server records.
