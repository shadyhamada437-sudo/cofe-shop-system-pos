using System.Data;
using CoffeeShopPOS.Data;
using CoffeeShopPOS.Dialogs;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.UserControls;

/// <summary>
/// Products / Menu management screen backed by SQL Server via ADO.NET.
/// Demonstrates DataSet/DataTable, SqlDataAdapter, BindingSource data binding,
/// parameterized search/filtering, CRUD, and SqlException handling.
/// </summary>
public partial class ProductsControl : UserControl
{
    private readonly ProductRepository _productRepo = new();
    private readonly CategoryRepository _categoryRepo = new();
    private readonly BindingSource _bindingSource = new();

    private readonly TextBox _searchBox;
    private readonly ComboBox _categoryFilter;
    private readonly DataGridView _grid;
    private List<Category> _categories = new();
    private bool _suppressFilterEvents;

    public ProductsControl()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeManager.MainBackground;
        Font = ThemeManager.BodyFont;
        Padding = new Padding(20);

        // ── Top bar ──
        var topBar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = ThemeManager.MainBackground };

        var title = new Label
        {
            Text = "☕ Products / Menu", Font = ThemeManager.SubHeaderFont, ForeColor = ThemeManager.MainText,
            AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft
        };

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };

        _searchBox = UIHelper.CreateSearchBox("🔍 Search products...");
        _searchBox.Width = 220;
        _searchBox.Margin = new Padding(0, 4, 10, 0);

        _categoryFilter = new ComboBox { Width = 170, Margin = new Padding(0, 4, 10, 0) };
        ThemeManager.StyleComboBox(_categoryFilter);

        var btnAdd = UIHelper.CreateIconButton("+ Add Product", ThemeManager.Success);
        btnAdd.Margin = new Padding(0);
        btnAdd.Click += (s, e) => AddProduct();

        right.Controls.AddRange(new Control[] { _searchBox, _categoryFilter, btnAdd });
        topBar.Controls.Add(right);
        topBar.Controls.Add(title);

        // ── Action bar ──
        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 48, BackColor = ThemeManager.MainBackground,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };
        var btnEdit = UIHelper.CreateIconButton("✏ Edit", ThemeManager.Primary);
        btnEdit.Click += (s, e) => EditSelected();
        var btnDelete = UIHelper.CreateIconButton("🗑 Delete", ThemeManager.Danger);
        btnDelete.Click += (s, e) => DeleteSelected();
        var btnToggle = UIHelper.CreateIconButton("⇄ Toggle Availability", ThemeManager.Secondary);
        btnToggle.MinimumSize = new Size(165, 40);
        btnToggle.Click += (s, e) => ToggleAvailability();
        actionBar.Controls.AddRange(new Control[] { btnEdit, btnDelete, btnToggle });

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

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", DataPropertyName = "Id", FillWeight = 30 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", DataPropertyName = "Name", FillWeight = 150 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CategoryName", HeaderText = "Category", DataPropertyName = "CategoryName", FillWeight = 90 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SellingPrice", HeaderText = "Selling Price", DataPropertyName = "SellingPrice",
            DefaultCellStyle = { Format = "C2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "CostPrice", HeaderText = "Cost Price", DataPropertyName = "CostPrice",
            DefaultCellStyle = { Format = "C2", Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "StockQuantity", HeaderText = "Stock", DataPropertyName = "StockQuantity", FillWeight = 50,
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "AvailableText", HeaderText = "Available", DataPropertyName = "AvailableText", FillWeight = 60
        });

        _grid.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "AvailableText" && e.Value != null)
            {
                bool avail = string.Equals(e.Value.ToString(), "Yes", StringComparison.OrdinalIgnoreCase);
                e.CellStyle!.ForeColor = avail ? ThemeManager.Success : ThemeManager.Danger;
                e.CellStyle.Font = ThemeManager.BodyBoldFont;
            }
        };
        _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditSelected(); };
        _grid.CellMouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
            {
                _grid.ClearSelection();
                _grid.Rows[e.RowIndex].Selected = true;
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            }
        };

        var menu = new ContextMenuStrip { Font = ThemeManager.BodyFont };
        menu.Items.Add("Edit", null, (s, e) => EditSelected());
        menu.Items.Add("Delete", null, (s, e) => DeleteSelected());
        menu.Items.Add("Toggle Availability", null, (s, e) => ToggleAvailability());
        _grid.ContextMenuStrip = menu;

        Controls.Add(_grid);
        Controls.Add(actionBar);
        Controls.Add(topBar);

        _categoryFilter.SelectedIndexChanged += (s, e) => { if (!_suppressFilterEvents) RefreshGrid(); };
        _searchBox.TextChanged += (s, e) => { if (!_suppressFilterEvents) RefreshGrid(); };

        LoadCategoriesFilter();
        RefreshGrid();
        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                LoadCategoriesFilter();
                RefreshGrid();
            }
        };
        Disposed += (_, _) => _bindingSource.Dispose();
    }

    private string SearchText => _searchBox.Text == (string?)_searchBox.Tag ? "" : _searchBox.Text.Trim();

    private void LoadCategoriesFilter()
    {
        try
        {
            _suppressFilterEvents = true;
            string? prevName = _categoryFilter.SelectedIndex > 0 ? _categoryFilter.SelectedItem?.ToString() : null;
            _categories = _categoryRepo.GetAll();
            _categoryFilter.Items.Clear();
            _categoryFilter.Items.Add("All Categories");
            foreach (var c in _categories)
                _categoryFilter.Items.Add(c.Name);

            int idx = prevName != null ? _categoryFilter.Items.IndexOf(prevName) : 0;
            _categoryFilter.SelectedIndex = idx >= 0 ? idx : 0;
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "loading categories", FindForm());
        }
        finally
        {
            _suppressFilterEvents = false;
        }
    }

    private void RefreshGrid()
    {
        try
        {
            int? selectedId = SelectedProductId;
            int? catId = null;
            if (_categoryFilter.SelectedIndex > 0 && _categoryFilter.SelectedItem is string catName)
                catId = _categories.FirstOrDefault(c => c.Name == catName)?.Id;

            DataSet ds = _productRepo.GetProductsAndCategoriesDataSet(SearchText, catId);
            _bindingSource.DataSource = ds.Tables["Products"];

            if (selectedId.HasValue)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.DataBoundItem is DataRowView drv && Convert.ToInt32(drv["Id"]) == selectedId.Value)
                    {
                        row.Selected = true;
                        break;
                    }
                }
            }
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "loading products", FindForm());
        }
    }

    private int? SelectedProductId
    {
        get
        {
            DataGridViewRow? row = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0] : _grid.CurrentRow;
            if (row?.DataBoundItem is DataRowView drv)
                return Convert.ToInt32(drv["Id"]);
            return null;
        }
    }

    private void AddProduct()
    {
        using var dlg = new ProductDialog();
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            _productRepo.Insert(dlg.Result);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "adding product", FindForm());
        }
    }

    private void EditSelected()
    {
        int? id = SelectedProductId;
        if (!id.HasValue)
        {
            MessageBox.Show("Please select a product first.", "Edit Product", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Product? product = _productRepo.GetById(id.Value);
            if (product == null)
            {
                MessageBox.Show("The selected product no longer exists in the database.", "Edit Product", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RefreshGrid();
                return;
            }

            using var dlg = new ProductDialog(product);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

            dlg.Result.Id = product.Id;
            _productRepo.Update(dlg.Result);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "updating product", FindForm());
        }
    }

    private void DeleteSelected()
    {
        int? id = SelectedProductId;
        if (!id.HasValue)
        {
            MessageBox.Show("Please select a product first.", "Delete Product", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string name = (_grid.CurrentRow?.DataBoundItem as DataRowView)?["Name"]?.ToString() ?? $"#{id.Value}";
        if (ConfirmationDialog.Show($"Delete product \"{name}\"?\nThis cannot be undone.", "Delete Product") != DialogResult.OK)
            return;

        try
        {
            _productRepo.Delete(id.Value);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "deleting product", FindForm());
        }
    }

    private void ToggleAvailability()
    {
        int? id = SelectedProductId;
        if (!id.HasValue) return;

        try
        {
            _productRepo.ToggleAvailability(id.Value);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "toggling product availability", FindForm());
        }
    }
}
