# ☕ Brew Haven – Coffee Shop POS System

**Course:** CS312 – Modern Development Tools  
**Technology Stack:** C# • .NET 8 • Windows Forms • GDI+ • ADO.NET (`Microsoft.Data.SqlClient`) • SQL Server LocalDB • Multithreading / Async (`Task`, `Thread`, `async/await`) • TCP/IP Networking (`TcpListener`, `TcpClient`, `NetworkStream`)

---

## 1. Project Description
**Brew Haven POS** is a complete desktop Point-of-Sale and Kitchen Display application for a coffee shop. It integrates all three CS312 course milestones into one unified Visual Studio solution (`CoffeeShopPOS.sln`):

- **Phase 1 – Windows Forms GUI & GDI+ Visualization:** Coffee-themed interface with 10 screens (`LoginForm`, `MainForm`, `DashboardControl`, `POSControl`, `ProductsControl`, `CategoriesControl`, `SalesControl`, `ReceiptControl`, `AnalyticsControl`, `KitchenNetworkControl`, `SettingsControl`), custom GDI+ bar/donut charts, and receipt print preview.
- **Phase 2 – ADO.NET & SQL Server Database Module:** Normalized 6-table relational database (`Categories`, `Products`, `Cashiers`, `AppSettings`, `Sales`, `SaleItems`), parameterized SQL commands, complete CRUD, search & filtering, `DataTable`/`DataSet`/`SqlDataAdapter` + `BindingSource`, `DataGridView`, input validation, `SqlException` handling, and ACID `SqlTransaction` (`Commit`/`Rollback`) on every sale.
- **Phase 3 – Multithreading, Asynchronous Programming & TCP Network Application:** Concurrent background analytics & inventory auditing with live progress reporting and cancellation, plus a multi-client asynchronous TCP Client/Server Kitchen Display module.

---

## 2. Solution Structure

```text
CS30_Final_Project/
├── CoffeeShopPOS.sln                   # Visual Studio Solution (3 projects)
├── Database/
│   └── CoffeeShopPOS_Database.sql      # Complete SQL Server schema + seed data
├── CoffeeShopPOS.Shared/               # Shared TCP protocol DTOs & UTF-8 framing
│   ├── NetworkMessage.cs
│   └── MessageFraming.cs
├── CoffeeShopPOS.KitchenServer/        # Multi-Client TCP Kitchen Display Server (WinForms)
│   ├── KitchenServerEngine.cs
│   ├── KitchenServerForm.cs / .Designer.cs
│   └── Program.cs
└── CoffeeShopPOS/                      # Main Coffee Shop POS Client Application (WinForms)
    ├── Data/                           # ADO.NET repositories & DatabaseInitializer
    ├── Dialogs/                        # Modal CRUD & confirmation dialogs
    ├── Forms/                          # LoginForm, MainForm
    ├── Helpers/                        # ThemeManager, UIHelper, AppSession
    ├── Models/                         # Domain models
    ├── Network/                        # PosNetworkClient (Async TCP Client)
    ├── Services/                       # BackgroundAuditService (Multithreading/Async)
    └── UserControls/                   # All POS screens including KitchenNetworkControl
```

---

## 3. Building and Running the Project

### Prerequisites
- **Visual Studio 2022** (with *.NET desktop development* workload) or **.NET 8 SDK**
- **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`)

### Build & Run in Visual Studio
1. Open `CoffeeShopPOS.sln` in Visual Studio 2022.
2. Restore NuGet packages and build the solution (`Ctrl + Shift + B`).
3. To test both Server and Client together, right-click the Solution → **Configure Startup Projects...** → select **Multiple startup projects** → set both `CoffeeShopPOS.KitchenServer` and `CoffeeShopPOS` to **Start**, then press `F5`.
   - Alternatively, right-click `CoffeeShopPOS.KitchenServer` → **Debug → Start New Instance**, then start `CoffeeShopPOS` (you can launch multiple instances of `CoffeeShopPOS` to test multi-client connections).

### Default Demo Login Credentials
- **Admin:** `admin` / `admin123`
- **Cashier:** `cashier` / `pass123`

---

## 4. Database Setup Instructions
- The application automatically runs `Database/CoffeeShopPOS_Database.sql` on startup via `DatabaseInitializer.EnsureDatabaseReady()` if the `CoffeeShopPOS` database does not yet exist on `(localdb)\MSSQLLocalDB`.
- To set up manually, execute `Database/CoffeeShopPOS_Database.sql` in SQL Server Management Studio (SSMS) or via `sqlcmd`:
  ```powershell
  sqlcmd -S "(localdb)\MSSQLLocalDB" -i "Database\CoffeeShopPOS_Database.sql"
  ```
- Connection string (defined in `CoffeeShopPOS/Data/DatabaseConnection.cs`):
  `Server=(localdb)\MSSQLLocalDB;Database=CoffeeShopPOS;Integrated Security=True;TrustServerCertificate=True;`

---

## 5. Network Configuration (IP Address & Port)
- **Default Server IP Address (Localhost):** `127.0.0.1`
- **Default TCP Port:** `5050`
- **Protocol:** TCP/IP with UTF-8 newline-delimited JSON message framing (`MessageFraming.cs`)

### Starting the Kitchen Display TCP Server
1. Run the `CoffeeShopPOS.KitchenServer` project.
2. Confirm the TCP Port (default `5050`) and click **▶ Start Server**.
3. The status badge turns green (`● Listening on port 5050`) and server activity is logged in real time.

### Connecting POS Clients (Single or Multi-Client)
1. Run one or more instances of `CoffeeShopPOS` and log in.
2. Open the **📡 Kitchen Network** page from the sidebar.
3. Verify **Server IP** (`127.0.0.1`), **Port** (`5050`), and **Terminal Name** (e.g., `POS-admin` or `POS-cashier`), then click **🔌 Connect**.
4. You can now:
   - Complete any real sale in **🛒 POS / New Sale** — after the SQL Server transaction commits, the order is automatically transmitted over TCP to the Kitchen Display Server.
   - Send kitchen notes, pings, or test orders from **📡 Kitchen Network**.
   - On the **Kitchen Server**, select an incoming order and click **🔥 Mark Preparing** or **✅ Mark Ready**, or send a **📢 Broadcast** announcement — all connected POS terminals receive the live update immediately.

---

## 6. Implemented Multithreading & Asynchronous Programming Features
- **Background Operations (`Task.Run` & Worker `Thread`):** `BackgroundAuditService` executes all 8 SQL Server analytics reports concurrently via `Task.Run()` while a dedicated background `Thread` (`BrewHaven-InventoryAuditWorker`) performs SQL Server product stock verification. `POSControl.CompleteSale` and `AnalyticsControl.GenerateReportAsync` also execute database work asynchronously so the UI never freezes.
- **Progress Reporting (`IProgress<AuditProgress>` / `Progress<T>`):** In **📈 Sales Analytics**, clicking **⚡ Run Full Audit (Async)** updates a live `ProgressBar` and status label (`Processing` → `In Progress (XX%)` → `Completed` / `Cancelled` / `Failed`) reflecting actual completed database stages.
- **Cooperative Cancellation (`CancellationTokenSource` / `CancellationToken`):** Clicking **⏹ Cancel** cancels the audit cleanly, catches `OperationCanceledException` separately from unexpected errors, restores UI controls in `finally`, and allows restarting the audit immediately.
- **Synchronization & Race Condition Prevention (`lock`):** Shared audit counters (`completedStages`, `totalRowsAnalyzed`, `findings`) and the server's connected-client dictionary (`_clients`) are protected with `lock` to guarantee thread safety and prevent race conditions.
- **Thread-Safe GUI Updates (`InvokeRequired` / `BeginInvoke`):** All cross-thread UI updates in `KitchenServerForm`, `KitchenNetworkControl`, and `AnalyticsControl` marshal safely to the UI thread without disabling cross-thread checks.

---

## 7. Implemented TCP Network Application Features
- **Multi-Client TCP Server (`KitchenServerEngine`):** Uses `TcpListener`, `Start()`, `AcceptTcpClientAsync()`, and `Stop()`. Supports multiple simultaneous POS clients independently via per-client async tasks and `lock`-synchronized client management.
- **Asynchronous TCP Client (`PosNetworkClient`):** Uses `TcpClient`, `ConnectAsync()`, `GetStream()`, continuous async receive loops (`ReadAsync`), and `SemaphoreSlim`-synchronized `WriteAsync` over `NetworkStream` using `Encoding.UTF8.GetBytes` / `Encoding.UTF8.GetString`.
- **Bidirectional & Continuous Communication:** Supports `REGISTER`, `ORDER`, `ORDER_STATUS`, `CHAT`, `BROADCAST`, `ACK`, and `PING`/`PONG` over persistent TCP connections with proper newline message framing and remote disconnect detection.
- **Graceful Shutdown, Validation & Exception Handling:** Validates IP address, port range, empty messages, and connection states; cleanly handles `SocketException`, `IOException`, and `OperationCanceledException`; supports restarting the server and reconnecting clients cleanly.
