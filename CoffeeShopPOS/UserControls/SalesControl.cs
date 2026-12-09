using System.Data;
using CoffeeShopPOS.Data;
using CoffeeShopPOS.Dialogs;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.UserControls;

/// <summary>
/// Sales / Transactions screen backed by SQL Server via ADO.NET.
/// Demonstrates combined parameterized SQL filtering, DataTable/BindingSource binding,
/// transaction details retrieval, and transactional cancellation with stock restoration.
/// </summary>
public partial class SalesControl : UserControl
{
    private readonly SaleRepository _saleRepo = new();
    private readonly BindingSource _bindingSource = new();

    private readonly TextBox _searchBox;
    private readonly DateTimePicker _from;
    private readonly DateTimePicker _to;
    private readonly ComboBox _payment;
    private readonly ComboBox _status;
    private readonly ComboBox _orderType;
    private readonly DataGridView _grid;
    private bool _suppressRefresh;

    public SalesControl()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeManager.MainBackground;
        Font = ThemeManager.BodyFont;
        Padding = new Padding(20);

        // ── Top bar ──
        var topBar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = ThemeManager.MainBackground };
        var title = new Label
        {
            Text = "📋 Sales / Transactions", Font = ThemeManager.SubHeaderFont, ForeColor = ThemeManager.MainText,
            AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft
        };
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };
        _searchBox = UIHelper.CreateSearchBox("🔍 Search transaction ID...");
        _searchBox.Width = 220;
        _searchBox.Margin = new Padding(0, 4, 10, 0);
        var btnRefresh = UIHelper.CreateIconButton("🔄 Refresh", ThemeManager.Primary);
        btnRefresh.Margin = new Padding(0);
        btnRefresh.Click += (s, e) => ResetFilters();
        right.Controls.AddRange(new Control[] { _searchBox, btnRefresh });
        topBar.Controls.Add(right);
        topBar.Controls.Add(title);

        // ── Filter row ──
        var filterRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 44, BackColor = ThemeManager.MainBackground,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };

        Label Lbl(string t) => new()
        {
            Text = t, AutoSize = true, Font = ThemeManager.SmallBoldFont, ForeColor = ThemeManager.SecondaryText,
            Margin = new Padding(0, 8, 4, 0)
        };
        ComboBox Combo(params string[] items)
        {
            var c = new ComboBox { Width = 110, Margin = new Padding(0, 3, 14, 0) };
            ThemeManager.StyleComboBox(c);
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        _from = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 105, Margin = new Padding(0, 3, 14, 0) };
        _to = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 105, Margin = new Padding(0, 3, 14, 0) };
        _payment = Combo("All", "Cash", "Card", "Other");
        _status = Combo("All", "Completed", "Cancelled", "Refunded");
        _orderType = Combo("All", "Dine In", "Takeaway");
        ResetDates();

        filterRow.Controls.AddRange(new Control[]
        {
            Lbl("From"), _from, Lbl("To"), _to, Lbl("Payment"), _payment, Lbl("Status"), _status, Lbl("Order"), _orderType
        });

        // ── Action bar ──
        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 48, BackColor = ThemeManager.MainBackground,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };
        var btnView = UIHelper.CreateIconButton("👁 View", ThemeManager.Primary);
        btnView.Click += (s, e) => ViewSelected();
        var btnPrint = UIHelper.CreateIconButton("🖨 Print Receipt", ThemeManager.Secondary);
        btnPrint.MinimumSize = new Size(140, 40);
        btnPrint.Click += (s, e) => PrintSelected();
        var btnCancel = UIHelper.CreateIconButton("✖ Cancel Sale", ThemeManager.Danger);
        btnCancel.MinimumSize = new Size(130, 40);
        btnCancel.Click += (s, e) => CancelSelected();
        actionBar.Controls.AddRange(new Control[] { btnView, btnPrint, btnCancel });

        // ── Data-bound Grid ──
        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AutoGenerateColumns = false,
            MultiSelect = false,
            DataSource = _bindingSource
        };
        ThemeManager.StyleDataGridView(_grid);
        UIHelper.SetDoubleBuffered(_grid);

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TransactionId", HeaderText = "Transaction ID", DataPropertyName = "TransactionId" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SaleDateTime", HeaderText = "Date/Time", DataPropertyName = "SaleDateTime", FillWeight = 120,
            DefaultCellStyle = { Format = "yyyy-MM-dd HH:mm" }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CashierName", HeaderText = "Cashier", DataPropertyName = "CashierName" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OrderTypeDisplay", HeaderText = "Order Type", DataPropertyName = "OrderTypeDisplay" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaymentMethod", HeaderText = "Payment", DataPropertyName = "PaymentMethod" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Subtotal", HeaderText = "Subtotal ($)", DataPropertyName = "Subtotal",
            DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Discount", HeaderText = "Discount ($)", DataPropertyName = "Discount",
            DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Tax", HeaderText = "Tax ($)", DataPropertyName = "Tax",
            DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Total", HeaderText = "Total ($)", DataPropertyName = "Total",
            DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Status", HeaderText = "Status", DataPropertyName = "Status",
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter }
        });

        _grid.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "Status" && e.Value != null)
            {
                if (Enum.TryParse<SaleStatus>(e.Value.ToString(), out var st))
                {
                    Color col = SaleDetailsDialog.StatusColor(st);
                    e.CellStyle!.BackColor = col;
                    e.CellStyle.SelectionBackColor = col;
                    e.CellStyle.ForeColor = Color.White;
                    e.CellStyle.SelectionForeColor = Color.White;
                    e.CellStyle.Font = ThemeManager.BodyBoldFont;
                }
            }
        };
        _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) ViewSelected(); };

        Controls.Add(_grid);
        Controls.Add(actionBar);
        Controls.Add(filterRow);
        Controls.Add(topBar);

        _searchBox.TextChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };
        _from.ValueChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };
        _to.ValueChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };
        _payment.SelectedIndexChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };
        _status.SelectedIndexChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };
        _orderType.SelectedIndexChanged += (s, e) => { if (!_suppressRefresh) RefreshGrid(); };

        RefreshGrid();
        VisibleChanged += (_, _) => { if (Visible) RefreshGrid(); };
        Disposed += (_, _) => _bindingSource.Dispose();
    }

    private string SearchText => _searchBox.Text == (string?)_searchBox.Tag ? "" : _searchBox.Text.Trim();

    private void ResetDates()
    {
        _from.Value = DateTime.Today.AddDays(-35);
        _to.Value = DateTime.Today;
    }

    private void ResetFilters()
    {
        _suppressRefresh = true;
        _searchBox.Text = (string)_searchBox.Tag!;
        _searchBox.ForeColor = ThemeManager.SecondaryText;
        ResetDates();
        _payment.SelectedIndex = 0;
        _status.SelectedIndex = 0;
        _orderType.SelectedIndex = 0;
        _suppressRefresh = false;
        RefreshGrid();
    }

    private void RefreshGrid()
    {
        try
        {
            int? selectedSaleId = SelectedSaleId;
            string? paymentFilter = _payment.SelectedIndex > 0 ? _payment.SelectedItem?.ToString() : null;
            string? statusFilter = _status.SelectedIndex > 0 ? _status.SelectedItem?.ToString() : null;
            string? orderFilter = _orderType.SelectedIndex > 0
                ? (_orderType.SelectedItem?.ToString() == "Dine In" ? "DineIn" : "Takeaway")
                : null;

            DataTable table = _saleRepo.GetSalesDataTable(
                SearchText, _from.Value.Date, _to.Value.Date, paymentFilter, statusFilter, orderFilter);
            _bindingSource.DataSource = table;

            if (selectedSaleId.HasValue)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.DataBoundItem is DataRowView drv && Convert.ToInt32(drv["Id"]) == selectedSaleId.Value)
                    {
                        row.Selected = true;
                        break;
                    }
                }
            }
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "loading sales history", FindForm());
        }
    }

    private int? SelectedSaleId
    {
        get
        {
            DataGridViewRow? row = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0] : _grid.CurrentRow;
            if (row?.DataBoundItem is DataRowView drv)
                return Convert.ToInt32(drv["Id"]);
            return null;
        }
    }

    private void ViewSelected()
    {
        int? id = SelectedSaleId;
        if (!id.HasValue)
        {
            MessageBox.Show("Please select a transaction first.", "View Sale", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Sale? sale = _saleRepo.GetByIdWithItems(id.Value);
            if (sale == null)
            {
                MessageBox.Show("Transaction not found in database.", "View Sale", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using var dlg = new SaleDetailsDialog(sale);
            dlg.ShowDialog(FindForm());
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "loading sale details", FindForm());
        }
    }

    private void PrintSelected()
    {
        int? id = SelectedSaleId;
        if (!id.HasValue)
        {
            MessageBox.Show("Please select a transaction first.", "Print Receipt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Sale? sale = _saleRepo.GetByIdWithItems(id.Value);
            if (sale != null && FindForm() is Forms.MainForm mainForm)
                mainForm.LoadPage(new ReceiptControl(sale));
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "loading receipt", FindForm());
        }
    }

    private void CancelSelected()
    {
        int? id = SelectedSaleId;
        if (!id.HasValue)
        {
            MessageBox.Show("Please select a transaction first.", "Cancel Sale", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var drv = _grid.CurrentRow?.DataBoundItem as DataRowView;
        string txnId = drv?["TransactionId"]?.ToString() ?? $"#{id.Value}";
        string statusText = drv?["Status"]?.ToString() ?? "";

        if (!string.Equals(statusText, "Completed", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show($"Only completed sales can be cancelled. This sale is already {statusText}.", "Cancel Sale",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (ConfirmationDialog.Show($"Cancel transaction {txnId} and restore product stock?", "Cancel Sale") != DialogResult.OK)
            return;

        try
        {
            _saleRepo.CancelSaleWithStockRestore(id.Value);
            RefreshGrid();
        }
        catch (Exception ex)
        {
            DatabaseConnection.ShowError(ex, "cancelling sale", FindForm());
        }
    }
}
