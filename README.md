# ☕ Brew Haven – Coffee Shop POS System

**Course:** CS312 – Modern Development Tools  
**Team:** Group 43  
**Solution:** `CoffeeShopPOS.sln` (.NET 8 • C# • Windows Forms • GDI+ • ADO.NET / SQL Server LocalDB • Multithreading & Async • TCP/IP Client/Server)

---

## A. Problem Definition & Requirements

### 1. Project Name
**Brew Haven – Coffee Shop Point-of-Sale (POS) & Kitchen Display System**

### 2. Project Description
**Brew Haven POS** is a complete, database-driven, multithreaded, and networked desktop application built in C# and .NET 8 Windows Forms. It streamlines daily coffee shop operations by unifying cashier checkout, menu and inventory management, SQL Server persistence, GDI+ analytics charts, receipt printing, background concurrent auditing, and real-time TCP communication between front-of-house POS terminals and a multi-client Kitchen Display Server.

### 3. Problem Definition
Small and medium-sized coffee shops using manual order slips or disconnected cash registers face recurring operational issues:
- **Checkout Errors & Delays:** Manual calculation of subtotals, discounts, taxes, and cash change slows down service and introduces arithmetic mistakes.
- **Inventory & Sales Desynchronization:** Without atomic database transactions linking sales to product inventory, stock counts drift and out-of-stock items are oversold.
- **Limited Analytical Visibility:** Shop managers lack real-time visual reporting across daily, weekly, monthly, category, product, and payment-method sales.
- **Unresponsive Desktop Interfaces:** Running heavy multi-report SQL queries or blocking network I/O on the UI thread causes desktop applications to freeze.
- **Kitchen Communication Bottlenecks:** Verbal callouts or paper tickets between cashiers and baristas lead to missed orders and no live order-preparation status feedback.

### 4. Project Objectives
- Provide an intuitive, coffee-themed Windows Forms desktop POS interface with fast order entry and automated billing.
- Persist all shop data reliably in a normalized relational SQL Server database using parameterized ADO.NET queries and ACID transactions.
- Visualize business KPIs, sales trends, and printable thermal receipts using custom GDI+ graphics.
- Keep the GUI responsive at all times through multithreading (`Thread`, `Task.Run`), `async`/`await`, progress reporting, cancellation, and `lock`-based synchronization.
- Enable real-time bidirectional communication between multiple POS terminals and a central Kitchen Display Server over TCP/IP.

### 5. Target Users & Main Actors
- **Administrator / Shop Manager:** Manages menu products, categories, shop/tax settings, sales history/refunds, GDI+ analytics reports, and background sales/inventory audits.
- **Cashier:** Authenticates at login, processes Dine-In and Takeaway customer orders, prints receipts, and connects to the Kitchen Display Network to transmit orders and receive preparation updates.
- **Kitchen / Barista Staff (Kitchen Server Operator):** Runs the Kitchen Display TCP Server, monitors incoming orders from multiple POS terminals, updates order statuses (`Preparing` / `Ready`), and broadcasts announcements to all connected cashiers.

### 6. Main Functional Requirements
1. **Authentication & Session Management:** Cashier/Admin login validated against SQL Server (`Cashiers` table).
2. **POS Checkout & Billing:** Searchable product catalog, category filters, shopping cart management, Dine-In/Takeaway selection, discount & tax calculation, Cash/Card/Other payment handling, atomic SQL transaction commit, and automatic TCP order dispatch.
3. **Catalog & Transaction CRUD:** Full Create, Read, Update, Delete, Search, and Filtering for Products, Categories, and Sales records with input validation.
4. **Receipts & Printing:** GDI+ thermal receipt preview and `PrintDocument` / `PrintPreviewDialog` support.
5. **Analytics & GDI+ Visualization:** Live Dashboard KPIs and 8 SQL-driven reports with custom GDI+ vertical/horizontal bar charts and CSV export.
6. **Multithreaded Background Audit:** Concurrent analysis of all 8 SQL reports plus a dedicated inventory worker thread with live `ProgressBar`, status updates, and cooperative cancellation.
7. **Multi-Client TCP Kitchen Display Network:** Concurrent TCP Server accepting multiple POS clients, live order tickets, status broadcasts (`Preparing`, `Ready`), announcements, `ACK` confirmations, and `PING`/`PONG` checks.

---

## B. Technical Documentation

### 1. Main Project Modules & Features
The Visual Studio solution (`CoffeeShopPOS.sln`) integrates three projects plus the SQL setup script:

```text
CS30_Final_Project/
├── CoffeeShopPOS.sln                   # Complete Visual Studio Solution (3 projects)
├── Database/
│   └── CoffeeShopPOS_Database.sql      # SQL Server schema (6 tables) + seed data
├── CoffeeShopPOS.Shared/               # Shared TCP protocol DTOs & UTF-8 message framing
│   ├── NetworkMessage.cs
│   └── MessageFraming.cs
├── CoffeeShopPOS.KitchenServer/        # Multi-Client TCP Kitchen Display Server (WinForms)
│   ├── KitchenServerEngine.cs
│   ├── KitchenServerForm.cs / .Designer.cs
│   └── Program.cs
└── CoffeeShopPOS/                      # Main Coffee Shop POS Client Application (WinForms)
    ├── Data/                           # ADO.NET repositories, DatabaseConnection, DatabaseInitializer
    ├── Dialogs/                        # ProductDialog, CategoryDialog, SaleDetailsDialog, ConfirmationDialog
    ├── Forms/                          # LoginForm, MainForm
    ├── Helpers/                        # ThemeManager, UIHelper, AppSession
    ├── Models/                         # Product, Category, Cashier, Sale, SaleItem, AppSettings
    ├── Network/                        # PosNetworkClient (Asynchronous TCP Client)
    ├── Services/                       # BackgroundAuditService (Multithreading & Async)
    └── UserControls/                   # Dashboard, POS, Sales, Products, Categories, Receipt, Analytics, KitchenNetwork, Settings
```

### 2. Technologies Used
- **Language & Framework:** C# 12, .NET 8 (`net8.0-windows`), Windows Forms
- **Graphics & Visualization:** GDI+ (`System.Drawing`, `System.Drawing.Drawing2D`, `PrintDocument`)
- **Database & Data Access:** SQL Server LocalDB (`(localdb)\MSSQLLocalDB`), ADO.NET (`Microsoft.Data.SqlClient` v5.2.2), `SqlConnection`, `SqlCommand`, `SqlDataReader`, `SqlDataAdapter`, `DataTable`/`DataSet`, `BindingSource`, `SqlTransaction`
- **Concurrency:** `Thread`, `Task`, `Task.Run()`, `async`/`await`, `IProgress<T>`/`Progress<T>`, `CancellationTokenSource`, `lock`, `SemaphoreSlim`, `InvokeRequired`/`BeginInvoke`
- **Networking:** `System.Net`, `System.Net.Sockets`, `TcpListener`, `TcpClient`, `NetworkStream`, UTF-8 JSON framing (`System.Text.Json`)

### 3. Build & Run Instructions
#### Prerequisites
- **Visual Studio 2022** with the **.NET desktop development** workload (or **.NET 8 SDK**)
- **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`)

#### Running in Visual Studio
1. Open `CoffeeShopPOS.sln` in Visual Studio 2022.
2. Build the solution (`Ctrl + Shift + B`) to restore NuGet packages and compile all 3 projects.
3. To launch Server and Client together: right-click the Solution → **Configure Startup Projects...** → choose **Multiple startup projects** → set both `CoffeeShopPOS.KitchenServer` and `CoffeeShopPOS` to **Start**, then press `F5`.
   - To test multi-client networking, launch an additional instance of `CoffeeShopPOS` via right-click → **Debug → Start New Instance**.

#### Demo Login Credentials
- **Admin:** `admin` / `admin123`
- **Cashier:** `cashier` / `pass123`

### 4. Database Setup Instructions
- **Automatic Setup:** On first startup, `DatabaseInitializer.EnsureDatabaseReady()` automatically executes `Database/CoffeeShopPOS_Database.sql` against `(localdb)\MSSQLLocalDB`, creating the `CoffeeShopPOS` database, all 6 tables (`Categories`, `Products`, `Cashiers`, `AppSettings`, `Sales`, `SaleItems`) with Primary Keys, Foreign Keys, CHECK/UNIQUE constraints, and initial seed records.
- **Manual Setup (Optional):**
  ```powershell
  sqlcmd -S "(localdb)\MSSQLLocalDB" -i "Database\CoffeeShopPOS_Database.sql"
  ```
- **Connection String** (`CoffeeShopPOS/Data/DatabaseConnection.cs`):
  ```text
  Server=(localdb)\MSSQLLocalDB;Database=CoffeeShopPOS;Integrated Security=True;TrustServerCertificate=True;
  ```

### 5. Required IP Address & Port Configuration
- **Default Server IP Address (Localhost):** `127.0.0.1`
- **Default TCP Port:** `5050`
- **Application Protocol:** UTF-8 Newline-Delimited JSON over TCP (`CoffeeShopPOS.Shared/MessageFraming.cs`)

### 6. Server Startup Instructions
1. Run the `CoffeeShopPOS.KitchenServer` project.
2. Verify the **TCP Port** is set to `5050` (valid range: `1024–65535`).
3. Click **▶ Start Server**.
4. Confirm the status indicator turns green (`● Listening on port 5050`) and the startup event appears in the **Server Network Activity Log**.

### 7. Client Connection Instructions
1. Run one or more instances of `CoffeeShopPOS` and log in.
2. Open **📡 Kitchen Network** from the left navigation sidebar.
3. Confirm **Server IP** (`127.0.0.1`), **Port** (`5050`), and **Terminal Name** (e.g., `POS-admin` or `POS-cashier`), then click **🔌 Connect**.
4. Once connected:
   - Any real sale completed in **🛒 POS / New Sale** is automatically transmitted over TCP to the Kitchen Display Server after the SQL transaction commits.
   - Cashiers can send kitchen notes, `Ping` checks, or test order tickets directly from **📡 Kitchen Network**.
   - Kitchen staff can select any order on `KitchenServerForm` and click **🔥 Mark Preparing** or **✅ Mark Ready**, or send a **📢 Broadcast** announcement to all connected terminals simultaneously.

### 8. Multithreading & Asynchronous Programming Features
- **Background Operations (`Task.Run` & Worker `Thread`):** `BackgroundAuditService.RunFullAuditAsync()` launches a dedicated background `Thread` (`BrewHaven-InventoryAuditWorker`) to audit all SQL Server products for low stock while concurrently executing all 8 SQL analytics reports across `Task.Run()` worker tasks. `POSControl.CompleteSale` and `AnalyticsControl.GenerateReportAsync` also run database work asynchronously to keep the UI responsive.
- **Progress Reporting (`IProgress<AuditProgress>` / `Progress<T>`):** In **📈 Sales Analytics**, clicking **⚡ Run Full Audit (Async)** updates a live `ProgressBar` and status label (`Processing` → `In Progress (XX%)` → `Completed` / `Cancelled` / `Failed`) reflecting actual completed stages.
- **Cooperative Cancellation (`CancellationTokenSource`):** Clicking **⏹ Cancel** safely cancels all active worker tasks/threads via `CancellationToken.ThrowIfCancellationRequested()`, catches `OperationCanceledException` separately from unexpected errors, restores UI controls in `finally`, and allows immediate restart.
- **Synchronization & Race Condition Prevention (`lock`):** Shared audit counters (`completedStages`, `totalRowsAnalyzed`, `productsChecked`, `lowStockProducts`) and the `findings` list—as well as the server's connected-client dictionary (`_clients`)—are guarded with `lock` to prevent race conditions.
- **Thread-Safe GUI Updates (`InvokeRequired` / `BeginInvoke`):** All cross-thread UI updates in `AnalyticsControl`, `KitchenServerForm`, and `KitchenNetworkControl` marshal safely to the UI thread without disabling cross-thread checks.

### 9. Network Application Features
- **Multi-Client TCP Server (`KitchenServerEngine`):** Uses `TcpListener`, `Start()`, `AcceptTcpClientAsync()`, and `Stop()`. Supports 2+ simultaneous POS clients independently using per-client async receive tasks, `lock`-synchronized client management, and per-client `SemaphoreSlim` write locking.
- **Asynchronous TCP Client (`PosNetworkClient`):** Uses `TcpClient`, `ConnectAsync()`, `GetStream()`, continuous async `ReadAsync` receive loops, and `WriteAsync` over `NetworkStream` using `Encoding.UTF8.GetBytes` / `Encoding.UTF8.GetString`.
- **Bidirectional Continuous Communication:** Exchanges `REGISTER`, `ORDER`, `ORDER_STATUS`, `CHAT`, `BROADCAST`, `ACK`, and `PING`/`PONG` messages over persistent TCP sessions with newline message framing and remote disconnect detection.
- **Validation, Graceful Shutdown & Error Handling:** Validates IP address, port range, empty messages, and connection states; handles `SocketException`, `IOException`, and `OperationCanceledException` cleanly; and supports stopping/restarting the server and reconnecting clients without leaking sockets.
