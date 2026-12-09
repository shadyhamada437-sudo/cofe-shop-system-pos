using System.Diagnostics;
using CoffeeShopPOS.Data;
using CoffeeShopPOS.Models;

namespace CoffeeShopPOS.Services;

/// <summary>
/// Progress snapshot reported from background threads to the UI thread via <see cref="IProgress{T}"/>.
/// </summary>
public sealed record AuditProgress(int Percentage, string State, string Message);

/// <summary>
/// Final aggregated output of a concurrent multi-report sales &amp; inventory audit.
/// </summary>
public sealed record AuditSummary(
    int ReportsProcessed,
    int TotalRowsAnalyzed,
    int ProductsChecked,
    int LowStockProducts,
    decimal TotalRevenue,
    int TotalTransactions,
    IReadOnlyList<string> Findings,
    TimeSpan Elapsed);

/// <summary>
/// Performs CPU/IO-intensive multi-report SQL analytics and inventory verification on background threads.
/// Demonstrates Task.Run(), dedicated worker Thread, async/await, IProgress&lt;T&gt;,
/// CancellationToken cooperative cancellation, and lock-based synchronization to prevent race conditions.
/// </summary>
public sealed class BackgroundAuditService
{
    private static readonly string[] ReportNames =
    {
        "Daily Sales",
        "Weekly Sales",
        "Monthly Sales",
        "Sales by Product",
        "Sales by Category",
        "Sales by Payment Method",
        "Best-Selling Products",
        "Cashier Summary"
    };

    private readonly AnalyticsRepository _analyticsRepo = new();
    private readonly ProductRepository _productRepo = new();

    /// <summary>
    /// Runs all 8 SQL analytics reports plus an inventory stock audit concurrently on background threads,
    /// protecting shared counters and findings lists with <c>lock</c>.
    /// </summary>
    public async Task<AuditSummary> RunFullAuditAsync(
        DateTime from,
        DateTime to,
        IProgress<AuditProgress>? progress,
        CancellationToken cancellationToken,
        bool includeUiPacing = true)
    {
        var sw = Stopwatch.StartNew();
        progress?.Report(new AuditProgress(0, "Processing", "Starting background sales & inventory audit..."));

        // Shared resources accessed concurrently by multiple worker threads/tasks;
        // every read/write is guarded by syncLock to prevent race conditions.
        object syncLock = new();
        int completedStages = 0;
        int totalRowsAnalyzed = 0;
        int productsChecked = 0;
        int lowStockProducts = 0;
        decimal totalRevenue = 0m;
        int totalTransactions = 0;
        var findings = new List<string>();
        const int totalStages = 9; // 8 analytics reports + 1 inventory worker thread

        void ReportStageComplete(string stageLabel, string finding)
        {
            int done;
            lock (syncLock)
            {
                completedStages++;
                done = completedStages;
                findings.Add(finding);
            }

            int pct = Math.Min(99, (int)Math.Round(done * 100.0 / totalStages));
            progress?.Report(new AuditProgress(pct, "In Progress", $"[{done}/{totalStages}] {stageLabel} ({pct}%)"));
        }

        // 1. Dedicated worker Thread for SQL Server Inventory & Low-Stock Verification.
        var inventoryTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inventoryThread = new Thread(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                List<Product> products = _productRepo.GetAll();
                int lowCount = 0;
                foreach (Product p in products)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (p.StockQuantity <= 10)
                        lowCount++;
                }

                lock (syncLock)
                {
                    productsChecked = products.Count;
                    lowStockProducts = lowCount;
                    totalRowsAnalyzed += products.Count;
                }

                ReportStageComplete(
                    "Inventory Stock Audit (Worker Thread)",
                    $"Inventory Audit: {products.Count} products checked, {lowCount} low-stock item(s).");

                inventoryTcs.TrySetResult(true);
            }
            catch (OperationCanceledException ex)
            {
                inventoryTcs.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                inventoryTcs.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "BrewHaven-InventoryAuditWorker"
        };
        inventoryThread.Start();

        // 2. Concurrent worker Tasks processing all 8 SQL analytics reports in controlled parallel batches.
        using var concurrencyGate = new SemaphoreSlim(2, 2);
        var reportTasks = new List<Task>();

        for (int i = 0; i < ReportNames.Length; i++)
        {
            int reportIndex = i;
            string reportName = ReportNames[i];

            reportTasks.Add(Task.Run(async () =>
            {
                await concurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    ReportResult result = _analyticsRepo.GenerateReport(from, to, reportIndex);

                    if (includeUiPacing)
                    {
                        await Task.Delay(180, cancellationToken).ConfigureAwait(false);
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    int rowCount = result.Table.Rows.Count;
                    lock (syncLock)
                    {
                        totalRowsAnalyzed += rowCount;
                        if (reportIndex == 0)
                        {
                            totalRevenue = result.TotalRevenue;
                            totalTransactions = result.TotalTransactions;
                        }
                    }

                    ReportStageComplete(
                        $"Analyzed {reportName}",
                        $"{reportName}: {rowCount} row(s), Revenue ${result.TotalRevenue:N2}");
                }
                finally
                {
                    concurrencyGate.Release();
                }
            }, cancellationToken));
        }

        reportTasks.Add(inventoryTcs.Task);

        // Wait for all concurrent workers to finish or propagate cancellation/errors cleanly.
        await Task.WhenAll(reportTasks).ConfigureAwait(false);

        sw.Stop();
        progress?.Report(new AuditProgress(100, "Completed",
            $"Completed: {totalRowsAnalyzed} records audited in {sw.Elapsed.TotalSeconds:0.00}s."));

        lock (syncLock)
        {
            return new AuditSummary(
                ReportsProcessed: ReportNames.Length,
                TotalRowsAnalyzed: totalRowsAnalyzed,
                ProductsChecked: productsChecked,
                LowStockProducts: lowStockProducts,
                TotalRevenue: totalRevenue,
                TotalTransactions: totalTransactions,
                Findings: findings.ToList(),
                Elapsed: sw.Elapsed);
        }
    }
}
