using System.Data;
using System.Drawing.Drawing2D;
using CoffeeShopPOS.Data;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.Models;
using CoffeeShopPOS.Services;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.UserControls;

/// <summary>
/// Sales analytics screen driven by SQL Server aggregations, DataSet/DataTable via SqlDataAdapter,
/// BindingSource data binding, and custom GDI+ visualization.
/// </summary>
public partial class AnalyticsControl : UserControl
{
    private enum ChartKind { VerticalBars, HorizontalBars }

    private sealed record ChartPoint(string Label, decimal Value, Color? Color = null);

    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    private static readonly string[] ReportTypes =
    {
        "Daily Sales", "Weekly Sales", "Monthly Sales", "Sales by Product",
        "Sales by Category", "Sales by Payment Method", "Best-Selling Products", "Cashier Summary"
    };

    private static readonly Color BlueAccent = Color.FromArgb(52, 120, 200);
    private static readonly Font KpiValueFont = new("Segoe UI", 18F, FontStyle.Bold);
    private static readonly Font ChartLabelFont = new("Segoe UI", 8F, FontStyle.Regular);
    private static readonly Font ChartValueFont = new("Segoe UI", 8F, FontStyle.Bold);

    private readonly AnalyticsRepository _analyticsRepo = new();
    private readonly BackgroundAuditService _auditService = new();
    private readonly BindingSource _bindingSource = new();
    private CancellationTokenSource? _auditCts;

    // ───────────── Controls ─────────────
    private readonly DateTimePicker _fromPicker = new();
    private readonly DateTimePicker _toPicker = new();
    private readonly ComboBox _reportCombo = new();
    private readonly Button _generateButton = new() { Text = "📊 Generate Report" };
    private readonly Button _exportButton = new() { Text = "📥 Export CSV" };
    private readonly Button _runAuditButton = new() { Text = "⚡ Run Full Audit (Async)" };
    private readonly Button _cancelAuditButton = new() { Text = "⏹ Cancel" };
    private readonly ProgressBar _auditProgressBar = new();
    private readonly Label _auditStatusLabel = new();
    private readonly BufferedPanel _chartPanel = new();
    private readonly DataGridView _grid = new();
    private Label _revenueValue = null!;
    private Label _transactionsValue = null!;
    private Label _avgValue = null!;
    private Label _bestSellerValue = null!;

    // ───────────── Chart state ─────────────
    private List<ChartPoint> _points = new();
    private ChartKind _chartKind = ChartKind.VerticalBars;
    private string _chartTitle = string.Empty;
    private string _xAxisTitle = string.Empty;
    private string _yAxisTitle = string.Empty;
    private bool _valueIsMoney = true;
    private bool _showLegend;

    private string Currency =>
        string.IsNullOrWhiteSpace(AppSession.Settings.Currency) ? "$" : AppSession.Settings.Currency;

    public AnalyticsControl()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeManager.MainBackground;
        Font = ThemeManager.BodyFont;
        AutoScroll = true;
        AutoScrollMinSize = new Size(900, 820);
        Padding = new Padding(24);

        BuildLayout();

        _fromPicker.Value = DateTime.Today.AddDays(-30);
        _toPicker.Value = DateTime.Today;
        _reportCombo.SelectedIndex = 0;

        _ = GenerateReportAsync();
        VisibleChanged += (_, _) => { if (Visible) _ = GenerateReportAsync(); };
        Disposed += (_, _) =>
        {
            _auditCts?.Cancel();
            _auditCts?.Dispose();
            _bindingSource.Dispose();
        };
    }

    // ───────────── Layout ─────────────
    private void BuildLayout()
    {
        ThemeManager.StyleDataGridView(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.AutoGenerateColumns = true;
        _grid.DataSource = _bindingSource;
        UIHelper.SetDoubleBuffered(_grid);

        _chartPanel.Dock = DockStyle.Fill;
        _chartPanel.BackColor = ThemeManager.CardBackground;
        _chartPanel.Paint += ChartPanel_Paint;
        var chartWrap = new Panel { Dock = DockStyle.Top, Height = 312, Padding = new Padding(0, 0, 0, 12) };
        chartWrap.Controls.Add(_chartPanel);

        var kpiTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1
        };
        for (int i = 0; i < 4; i++) kpiTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        kpiTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        kpiTable.Controls.Add(CreateKpiCard("Total Revenue", ThemeManager.Success, out _revenueValue, false), 0, 0);
        kpiTable.Controls.Add(CreateKpiCard("Transactions", BlueAccent, out _transactionsValue, false), 1, 0);
        kpiTable.Controls.Add(CreateKpiCard("Avg Value", ThemeManager.Primary, out _avgValue, false), 2, 0);
        kpiTable.Controls.Add(CreateKpiCard("Best Seller", ThemeManager.Warning, out _bestSellerValue, true), 3, 0);
        var kpiWrap = new Panel { Dock = DockStyle.Top, Height = 114, Padding = new Padding(0, 0, 0, 14) };
        kpiWrap.Controls.Add(kpiTable);

        var title = new Label
        {
            Text = "📈 Sales Analytics",
            Font = ThemeManager.SubHeaderFont,
            ForeColor = ThemeManager.MainText,
            Dock = DockStyle.Top,
            Height = 46,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _fromPicker.Format = DateTimePickerFormat.Short;
        _toPicker.Format = DateTimePickerFormat.Short;
        foreach (var dtp in new[] { _fromPicker, _toPicker })
        {
            dtp.Font = ThemeManager.BodyFont;
            dtp.Width = 125;
            dtp.Margin = new Padding(0, 4, 16, 0);
        }

        _reportCombo.Items.AddRange(ReportTypes);
        ThemeManager.StyleComboBox(_reportCombo);
        _reportCombo.Width = 230;
        _reportCombo.Margin = new Padding(0, 4, 16, 0);
        _reportCombo.SelectedIndexChanged += (_, _) => _ = GenerateReportAsync();

        ThemeManager.StyleButton(_generateButton, true);
        _generateButton.Size = new Size(170, 36);
        _generateButton.Margin = new Padding(0, 0, 12, 0);
        _generateButton.Click += async (_, _) => await GenerateReportAsync();

        ThemeManager.StyleButton(_exportButton, false);
        _exportButton.Size = new Size(130, 36);
        _exportButton.Margin = new Padding(0);
        _exportButton.Click += (_, _) => ExportCurrentReportCsv();

        var filters = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight
        };
        filters.Controls.Add(CreateFilterLabel("From:"));
        filters.Controls.Add(_fromPicker);
        filters.Controls.Add(CreateFilterLabel("To:"));
        filters.Controls.Add(_toPicker);
        filters.Controls.Add(CreateFilterLabel("Report:"));
        filters.Controls.Add(_reportCombo);
        filters.Controls.Add(_generateButton);
        filters.Controls.Add(_exportButton);

        var topBar = new Panel { Dock = DockStyle.Top, Height = 100, Padding = new Padding(0, 0, 0, 10) };
        topBar.Controls.Add(filters);
        topBar.Controls.Add(title);

        // ───────────── Async Background Audit & Progress Bar ─────────────
        var auditCard = new Panel
        {
            Dock = DockStyle.Top,
            Height = 58,
            BackColor = ThemeManager.CardBackground,
            Padding = new Padding(12, 10, 12, 10)
        };
        auditCard.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, auditCard.Width - 1, auditCard.Height - 1);
        };

        ThemeManager.StylePrimaryButton(_runAuditButton);
        _runAuditButton.Size = new Size(195, 34);
        _runAuditButton.Location = new Point(12, 12);
        _runAuditButton.Click += RunAuditButton_Click;

        ThemeManager.StyleDangerButton(_cancelAuditButton);
        _cancelAuditButton.Size = new Size(96, 34);
        _cancelAuditButton.Location = new Point(216, 12);
        _cancelAuditButton.Enabled = false;
        _cancelAuditButton.Click += CancelAuditButton_Click;

        _auditProgressBar.Minimum = 0;
        _auditProgressBar.Maximum = 100;
        _auditProgressBar.Value = 0;
        _auditProgressBar.Style = ProgressBarStyle.Continuous;
        _auditProgressBar.Size = new Size(210, 22);
        _auditProgressBar.Location = new Point(324, 18);

        _auditStatusLabel.Text = "Ready — Background multi-report & inventory audit idle.";
        _auditStatusLabel.Font = ThemeManager.SmallBoldFont;
        _auditStatusLabel.ForeColor = ThemeManager.SecondaryText;
        _auditStatusLabel.AutoSize = false;
        _auditStatusLabel.AutoEllipsis = true;
        _auditStatusLabel.Location = new Point(546, 18);
        _auditStatusLabel.Size = new Size(340, 24);
        _auditStatusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        auditCard.Resize += (_, _) =>
        {
            _auditStatusLabel.Width = Math.Max(180, auditCard.Width - 560);
        };

        auditCard.Controls.AddRange(new Control[]
        {
            _runAuditButton, _cancelAuditButton, _auditProgressBar, _auditStatusLabel
        });
        var auditWrap = new Panel { Dock = DockStyle.Top, Height = 70, Padding = new Padding(0, 0, 0, 12) };
        auditWrap.Controls.Add(auditCard);

        Controls.Add(_grid);
        Controls.Add(chartWrap);
        Controls.Add(kpiWrap);
        Controls.Add(auditWrap);
        Controls.Add(topBar);
    }

    private static Label CreateFilterLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = ThemeManager.BodyBoldFont,
        ForeColor = ThemeManager.SecondaryText,
        Margin = new Padding(0, 9, 6, 0)
    };

    private static Panel CreateKpiCard(string title, Color accent, out Label valueLabel, bool lastCard)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.CardBackground,
            Margin = new Padding(0, 0, lastCard ? 0 : 12, 0)
        };

        var strip = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = accent };
        var titleLabel = new Label
        {
            Text = title,
            Font = ThemeManager.SmallBoldFont,
            ForeColor = ThemeManager.SecondaryText,
            Dock = DockStyle.Top,
            Height = 34,
            Padding = new Padding(16, 14, 0, 0),
            AutoSize = false
        };
        valueLabel = new Label
        {
            Text = "—",
            Font = KpiValueFont,
            ForeColor = ThemeManager.MainText,
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 0, 8, 10),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            AutoSize = false
        };

        card.Controls.Add(valueLabel);
        card.Controls.Add(titleLabel);
        card.Controls.Add(strip);
        return card;
    }

    // ───────────── Report generation (Async) ─────────────
    private async Task GenerateReportAsync()
    {
        var from = _fromPicker.Value.Date;
        var to = _toPicker.Value.Date;
        if (from > to)
        {
            MessageBox.Show("The 'From' date must be on or before the 'To' date.", "Invalid Date Range",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int reportIndex = _reportCombo.SelectedIndex;
        if (reportIndex < 0)
            return;

        _generateButton.Enabled = false;
        ReportResult result;
        try
        {
            result = await Task.Run(() => _analyticsRepo.GenerateReport(from, to, reportIndex));
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "generating analytics report", FindForm());
            return;
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Failed to generate report:\n{ex.Message}", "Report Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally
        {
            if (!IsDisposed)
                _generateButton.Enabled = true;
        }

        if (IsDisposed)
            return;

        _revenueValue.Text = Money(result.TotalRevenue);
        _transactionsValue.Text = result.TotalTransactions.ToString();
        _avgValue.Text = Money(result.AvgValue);
        _bestSellerValue.Text = result.BestSeller;

        // Add calculated % of Total column when Payment Method report is selected
        if (reportIndex == 5 && !result.Table.Columns.Contains("PercentOfTotal"))
        {
            result.Table.Columns.Add("PercentOfTotal", typeof(string));
            foreach (DataRow row in result.Table.Rows)
            {
                decimal rev = Convert.ToDecimal(row["Revenue"]);
                decimal pct = result.TotalRevenue > 0 ? rev / result.TotalRevenue * 100m : 0m;
                row["PercentOfTotal"] = $"{pct:0.0}%";
            }
        }

        // Bind DataTable to DataGridView via BindingSource
        _bindingSource.DataSource = result.Table;
        FormatBoundGridColumns(reportIndex);

        BuildChartFromTable(result.Table, reportIndex);
        _chartPanel.Invalidate();
    }

    private void FormatBoundGridColumns(int reportIndex)
    {
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            if (col.Name is "Revenue" or "AvgOrder")
            {
                col.DefaultCellStyle.Format = $"{Currency}#,##0.00";
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            else if (col.Name is "Transactions" or "QtySold" or "Products" or "PercentOfTotal")
            {
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }

            if (col.Name == "SaleDay") col.HeaderText = "Date";
            else if (col.Name == "WeekStart") col.HeaderText = "Week Starting";
            else if (col.Name == "MonthStart") { col.HeaderText = "Month"; col.DefaultCellStyle.Format = "MMMM yyyy"; }
            else if (col.Name == "QtySold") col.HeaderText = "Qty Sold";
            else if (col.Name == "AvgOrder") col.HeaderText = "Avg Order";
            else if (col.Name == "PercentOfTotal") col.HeaderText = "% of Total";
        }
    }

    private void BuildChartFromTable(DataTable table, int reportIndex)
    {
        var points = new List<ChartPoint>();
        var paymentColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            ["Cash"] = ThemeManager.Success,
            ["Card"] = BlueAccent,
            ["Other"] = ThemeManager.Warning
        };

        switch (reportIndex)
        {
            case 1: // Weekly
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint($"{Convert.ToDateTime(r["WeekStart"]):MMM dd}", Convert.ToDecimal(r["Revenue"])));
                SetChart("Weekly Sales — Revenue", "Week Starting", $"Revenue ({Currency})", ChartKind.VerticalBars, points, true);
                break;

            case 2: // Monthly
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint($"{Convert.ToDateTime(r["MonthStart"]):MMM yy}", Convert.ToDecimal(r["Revenue"])));
                SetChart("Monthly Sales — Revenue", "Month", $"Revenue ({Currency})", ChartKind.VerticalBars, points, true);
                break;

            case 3: // By Product
                foreach (DataRow r in table.AsEnumerable().Take(10))
                    points.Add(new ChartPoint(r["Product"].ToString() ?? "", Convert.ToDecimal(r["Revenue"])));
                SetChart("Sales by Product — Revenue", $"Revenue ({Currency})", "Product", ChartKind.HorizontalBars, points, true);
                break;

            case 4: // By Category
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint(r["Category"].ToString() ?? "", Convert.ToDecimal(r["Revenue"])));
                SetChart("Sales by Category — Revenue", $"Revenue ({Currency})", "Category", ChartKind.HorizontalBars, points, true);
                break;

            case 5: // Payment Method
                foreach (DataRow r in table.Rows)
                {
                    string m = r["Method"].ToString() ?? "";
                    points.Add(new ChartPoint(m, Convert.ToDecimal(r["Revenue"]),
                        paymentColors.TryGetValue(m, out Color c) ? c : ThemeManager.Primary));
                }
                SetChart("Sales by Payment Method — Revenue", "Payment Method", $"Revenue ({Currency})",
                    ChartKind.VerticalBars, points, true, legend: true);
                break;

            case 6: // Best Selling
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint(r["Product"].ToString() ?? "", Convert.ToDecimal(r["QtySold"])));
                SetChart("Best-Selling Products — Quantity Sold", "Quantity Sold", "Product", ChartKind.HorizontalBars, points, false);
                break;

            case 7: // Cashier Summary
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint(r["Cashier"].ToString() ?? "", Convert.ToDecimal(r["Revenue"])));
                SetChart("Cashier Summary — Revenue", "Cashier", $"Revenue ({Currency})", ChartKind.VerticalBars, points, true);
                break;

            default: // Daily
                foreach (DataRow r in table.Rows)
                    points.Add(new ChartPoint($"{Convert.ToDateTime(r["SaleDay"]):MM/dd}", Convert.ToDecimal(r["Revenue"])));
                SetChart("Daily Sales — Revenue", "Date", $"Revenue ({Currency})", ChartKind.VerticalBars, points, true);
                break;
        }
    }

    private void SetChart(string title, string xTitle, string yTitle, ChartKind kind,
        List<ChartPoint> points, bool money, bool legend = false)
    {
        _chartTitle = title;
        _xAxisTitle = xTitle;
        _yAxisTitle = yTitle;
        _chartKind = kind;
        _points = points;
        _valueIsMoney = money;
        _showLegend = legend;
    }

    private string Money(decimal value, string format = "N2") => Currency + value.ToString(format);

    private void ExportCurrentReportCsv()
    {
        if (_bindingSource.DataSource is not DataTable table || table.Rows.Count == 0)
        {
            MessageBox.Show("No report rows to export.", "Export CSV", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"CoffeeShopPOS_Report_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };
        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            var lines = new List<string>
            {
                string.Join(",", table.Columns.Cast<DataColumn>().Select(c => $"\"{c.ColumnName}\""))
            };
            foreach (DataRow row in table.Rows)
            {
                lines.Add(string.Join(",", row.ItemArray.Select(v => $"\"{v?.ToString()?.Replace("\"", "\"\"")}\"")));
            }
            File.WriteAllLines(sfd.FileName, lines);
            MessageBox.Show("Report exported successfully!", "Export CSV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not export report: {ex.Message}", "Export CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ───────────── Chart painting ─────────────
    private void ChartPanel_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = _chartPanel.ClientRectangle;

        using (var border = new Pen(Color.FromArgb(40, 0, 0, 0)))
            g.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);

        using (var titleBrush = new SolidBrush(ThemeManager.MainText))
            g.DrawString(_chartTitle, ThemeManager.TitleFont, titleBrush, 16, 10);

        if (_points.Count == 0)
        {
            using var brush = new SolidBrush(ThemeManager.SecondaryText);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("No sales data for the selected period.", ThemeManager.BodyFont, brush,
                new RectangleF(0, 0, bounds.Width, bounds.Height), fmt);
            return;
        }

        if (_showLegend) DrawLegend(g, bounds);

        if (_chartKind == ChartKind.VerticalBars) DrawVerticalBars(g, bounds);
        else DrawHorizontalBars(g, bounds);
    }

    private void DrawLegend(Graphics g, Rectangle bounds)
    {
        using var textBrush = new SolidBrush(ThemeManager.MainText);
        float x = bounds.Width - 20;
        for (int i = _points.Count - 1; i >= 0; i--)
        {
            var p = _points[i];
            var size = g.MeasureString(p.Label, ChartLabelFont);
            x -= size.Width;
            g.DrawString(p.Label, ChartLabelFont, textBrush, x, 15);
            x -= 16;
            using var swatch = new SolidBrush(p.Color ?? ThemeManager.Primary);
            g.FillRectangle(swatch, x, 17, 12, 12);
            x -= 18;
        }
    }

    private decimal AxisMax()
    {
        decimal max = _points.Max(p => p.Value);
        if (!_valueIsMoney) max = Math.Max(max, 5m);
        if (max <= 0) return 1m;

        double d = (double)max;
        double mag = Math.Pow(10, Math.Floor(Math.Log10(d)));
        double norm = d / mag;
        double nice = norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 5 ? 5 : 10;
        return (decimal)(nice * mag);
    }

    private string FormatAxis(decimal v)
    {
        string text = v >= 1000 ? $"{v / 1000m:0.#}k" : v.ToString("0.##");
        return _valueIsMoney ? Currency + text : text;
    }

    private string FormatValue(decimal v, bool compact)
    {
        if (!_valueIsMoney) return v.ToString("0");
        return Currency + v.ToString(compact ? "N0" : "N2");
    }

    private void DrawVerticalBars(Graphics g, Rectangle bounds)
    {
        const int left = 72, right = 24, top = 46, bottom = 58;
        var plot = new Rectangle(left, top, bounds.Width - left - right, bounds.Height - top - bottom);
        if (plot.Width < 60 || plot.Height < 60) return;

        decimal max = AxisMax();
        using var gridPen = new Pen(Color.FromArgb(230, 225, 218));
        using var axisPen = new Pen(ThemeManager.SecondaryText);
        using var textBrush = new SolidBrush(ThemeManager.SecondaryText);
        using var mainBrush = new SolidBrush(ThemeManager.MainText);
        using var rightFmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
        using var valueFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far };

        const int steps = 5;
        for (int i = 0; i <= steps; i++)
        {
            float y = plot.Bottom - plot.Height * i / (float)steps;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            g.DrawString(FormatAxis(max * i / steps), ChartLabelFont, textBrush,
                new RectangleF(28, y - 9, left - 34, 18), rightFmt);
        }
        g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
        g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

        int n = _points.Count;
        float slot = plot.Width / (float)n;
        float barW = Math.Min(slot * 0.6f, 72f);
        int step = Math.Max(1, (int)Math.Ceiling(54f / slot));
        for (int i = 0; i < n; i++)
        {
            var p = _points[i];
            float h = (float)(p.Value / max) * plot.Height;
            float cx = plot.Left + slot * i + slot / 2f;
            var bar = new RectangleF(cx - barW / 2f, plot.Bottom - h, barW, h);
            using (var fill = new SolidBrush(p.Color ?? ThemeManager.Primary))
                g.FillRectangle(fill, bar);

            if (i % step == 0)
            {
                g.DrawString(FormatValue(p.Value, slot < 70), ChartValueFont, mainBrush,
                    new RectangleF(cx - 45, bar.Top - 20, 90, 18), valueFmt);
                g.DrawString(p.Label, ChartLabelFont, textBrush,
                    new RectangleF(cx - 45, plot.Bottom + 5, 90, 18), centerFmt);
            }
        }

        g.DrawString(_xAxisTitle, ChartLabelFont, mainBrush,
            new RectangleF(plot.Left, bounds.Height - 24, plot.Width, 18), centerFmt);
        DrawRotatedTitle(g, _yAxisTitle, 12, plot.Top + plot.Height / 2f, mainBrush);
    }

    private void DrawHorizontalBars(Graphics g, Rectangle bounds)
    {
        const int right = 80, top = 46, bottom = 58;
        float labelWidth = _points.Max(p => g.MeasureString(p.Label, ChartLabelFont).Width);
        int left = (int)Math.Min(labelWidth, 180f) + 44;
        var plot = new Rectangle(left, top, bounds.Width - left - right, bounds.Height - top - bottom);
        if (plot.Width < 60 || plot.Height < 40) return;

        decimal max = AxisMax();
        using var gridPen = new Pen(Color.FromArgb(230, 225, 218));
        using var axisPen = new Pen(ThemeManager.SecondaryText);
        using var textBrush = new SolidBrush(ThemeManager.SecondaryText);
        using var mainBrush = new SolidBrush(ThemeManager.MainText);
        using var rowFmt = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
        using var valueFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };

        const int steps = 5;
        for (int i = 0; i <= steps; i++)
        {
            float x = plot.Left + plot.Width * i / (float)steps;
            g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            g.DrawString(FormatAxis(max * i / steps), ChartLabelFont, textBrush,
                new RectangleF(x - 30, plot.Bottom + 5, 60, 18), centerFmt);
        }
        g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
        g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

        int n = _points.Count;
        float slot = plot.Height / (float)n;
        float barH = Math.Min(slot * 0.6f, 30f);
        for (int i = 0; i < n; i++)
        {
            var p = _points[i];
            float w = (float)(p.Value / max) * plot.Width;
            float cy = plot.Top + slot * i + slot / 2f;
            var bar = new RectangleF(plot.Left, cy - barH / 2f, w, barH);
            using (var fill = new SolidBrush(p.Color ?? ThemeManager.Primary))
                g.FillRectangle(fill, bar);

            g.DrawString(p.Label, ChartLabelFont, mainBrush,
                new RectangleF(30, cy - 10, left - 36, 20), rowFmt);
            g.DrawString(FormatValue(p.Value, false), ChartValueFont, mainBrush,
                new RectangleF(bar.Right + 6, cy - 10, 80, 20), valueFmt);
        }

        g.DrawString(_xAxisTitle, ChartLabelFont, mainBrush,
            new RectangleF(plot.Left, bounds.Height - 24, plot.Width, 18), centerFmt);
        DrawRotatedTitle(g, _yAxisTitle, 12, plot.Top + plot.Height / 2f, mainBrush);
    }

    private static void DrawRotatedTitle(Graphics g, string text, float x, float centerY, Brush brush)
    {
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var state = g.Save();
        g.TranslateTransform(x, centerY);
        g.RotateTransform(-90);
        g.DrawString(text, ChartLabelFont, brush, 0, 0, fmt);
        g.Restore(state);
    }

    // ───────────── Multithreaded Background Audit (Progress + Cancellation) ─────────────

    private async void RunAuditButton_Click(object? sender, EventArgs e)
    {
        var from = _fromPicker.Value.Date;
        var to = _toPicker.Value.Date;
        if (from > to)
        {
            MessageBox.Show(FindForm(), "The 'From' date must be on or before the 'To' date.", "Invalid Date Range",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _auditCts?.Dispose();
        _auditCts = new CancellationTokenSource();
        CancellationToken token = _auditCts.Token;

        _runAuditButton.Enabled = false;
        _cancelAuditButton.Enabled = true;
        _auditProgressBar.Value = 0;
        SetAuditStatusSafe("Processing: Launching worker threads...", ThemeManager.Primary);

        var progress = new Progress<AuditProgress>(p =>
        {
            if (IsDisposed) return;
            _auditProgressBar.Value = Math.Clamp(p.Percentage, 0, 100);
            Color stateColor = p.State == "Completed" ? ThemeManager.Success : ThemeManager.Primary;
            SetAuditStatusSafe($"{p.State}: {p.Message}", stateColor);
        });

        try
        {
            AuditSummary summary = await _auditService.RunFullAuditAsync(from, to, progress, token);

            if (IsDisposed) return;

            _auditProgressBar.Value = 100;
            SetAuditStatusSafe(
                $"Completed: {summary.ReportsProcessed} reports & {summary.ProductsChecked} products audited ({summary.LowStockProducts} low-stock) in {summary.Elapsed.TotalSeconds:0.00}s.",
                ThemeManager.Success);

            string detailText =
                $"Full Background Sales & Inventory Audit Completed!\n\n" +
                $"• Reports Analyzed: {summary.ReportsProcessed}\n" +
                $"• Total Rows Processed: {summary.TotalRowsAnalyzed}\n" +
                $"• Products Checked (Worker Thread): {summary.ProductsChecked}\n" +
                $"• Low-Stock Products (<=10): {summary.LowStockProducts}\n" +
                $"• Total Revenue in Range: {Money(summary.TotalRevenue)} ({summary.TotalTransactions} txn)\n" +
                $"• Duration: {summary.Elapsed.TotalSeconds:0.00} seconds";

            MessageBox.Show(FindForm(), detailText, "Background Audit Complete",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetAuditStatusSafe("Cancelled: Background audit was stopped safely by the user.", ThemeManager.Warning);
            }
        }
        catch (SqlException ex)
        {
            if (!IsDisposed)
            {
                SetAuditStatusSafe($"Failed: Database error — {ex.Message}", ThemeManager.Danger);
                DatabaseConnection.ShowError(ex, "running background sales & inventory audit", FindForm());
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                SetAuditStatusSafe($"Failed: {ex.Message}", ThemeManager.Danger);
                MessageBox.Show(FindForm(), $"Background audit failed:\n{ex.Message}", "Audit Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _runAuditButton.Enabled = true;
                _cancelAuditButton.Enabled = false;
            }
            _auditCts?.Dispose();
            _auditCts = null;
        }
    }

    private void CancelAuditButton_Click(object? sender, EventArgs e)
    {
        if (_auditCts == null || _auditCts.IsCancellationRequested)
            return;

        _cancelAuditButton.Enabled = false;
        SetAuditStatusSafe("Cancelling background audit...", ThemeManager.Warning);
        _auditCts.Cancel();
    }

    /// <summary>
    /// Thread-safe helper using InvokeRequired / BeginInvoke to update the audit status label.
    /// </summary>
    private void SetAuditStatusSafe(string text, Color foreColor)
    {
        if (IsDisposed || Disposing) return;

        if (_auditStatusLabel.InvokeRequired)
        {
            try
            {
                _auditStatusLabel.BeginInvoke(() => SetAuditStatusSafe(text, foreColor));
            }
            catch (ObjectDisposedException)
            {
                // Control already disposed.
            }
            catch (InvalidOperationException)
            {
                // Handle not created.
            }
            return;
        }

        _auditStatusLabel.Text = text;
        _auditStatusLabel.ForeColor = foreColor;
    }
}
