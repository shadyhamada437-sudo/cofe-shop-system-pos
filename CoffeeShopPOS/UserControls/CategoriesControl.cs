using System.Data;
using CoffeeShopPOS.Data;
using CoffeeShopPOS.Dialogs;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.Models;
using Microsoft.Data.SqlClient;

namespace CoffeeShopPOS.UserControls;

/// <summary>
/// Categories management screen backed by SQL Server via ADO.NET.
/// Uses DataTable + BindingSource data binding and prevents deleting categories with products.
/// </summary>
public partial class CategoriesControl : UserControl
{
    private readonly CategoryRepository _categoryRepo = new();
    private readonly BindingSource _bindingSource = new();

    private readonly TextBox _searchBox;
    private readonly DataGridView _grid;

    public CategoriesControl()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeManager.MainBackground;
        Font = ThemeManager.BodyFont;
        Padding = new Padding(20);

        // ── Top bar ──
        var topBar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = ThemeManager.MainBackground };
        var title = new Label
        {
            Text = "📁 Categories", Font = ThemeManager.SubHeaderFont, ForeColor = ThemeManager.MainText,
            AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft
        };
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };
        _searchBox = UIHelper.CreateSearchBox("🔍 Search categories...");
        _searchBox.Width = 220;
        _searchBox.Margin = new Padding(0, 4, 10, 0);
        var btnAdd = UIHelper.CreateIconButton("+ Add Category", ThemeManager.Success);
        btnAdd.Margin = new Padding(0);
        btnAdd.Click += (s, e) => AddCategory();
        right.Controls.AddRange(new Control[] { _searchBox, btnAdd });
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
        actionBar.Controls.AddRange(new Control[] { btnEdit, btnDelete });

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
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", DataPropertyName = "Name", FillWeight = 80 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", DataPropertyName = "Description", FillWeight = 200 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ProductCount", HeaderText = "Product Count", DataPropertyName = "ProductCount", FillWeight = 60,
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight }
        });

        _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditSelected(); };

        Controls.Add(_grid);
        Controls.Add(actionBar);
        Controls.Add(topBar);

        _searchBox.TextChanged += (s, e) => RefreshGrid();
        RefreshGrid();
        VisibleChanged += (_, _) => { if (Visible) RefreshGrid(); };
        Disposed += (_, _) => _bindingSource.Dispose();
    }

    private string SearchText => _searchBox.Text == (string?)_searchBox.Tag ? "" : _searchBox.Text.Trim();

    private void RefreshGrid()
    {
        try
        {
            int? selectedId = SelectedCategory?.Id;
            DataTable table = _categoryRepo.GetCategoriesDataTable(SearchText);
            _bindingSource.DataSource = table;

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
            DatabaseConnection.ShowError(ex, "loading categories", FindForm());
        }
    }

    private Category? SelectedCategory
    {
        get
        {
            DataGridViewRow? row = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0] : _grid.CurrentRow;
            if (row?.DataBoundItem is not DataRowView drv) return null;
            return new Category
            {
                Id = Convert.ToInt32(drv["Id"]),
                Name = drv["Name"]?.ToString() ?? string.Empty,
                Description = drv["Description"]?.ToString() ?? string.Empty
            };
        }
    }

    private void AddCategory()
    {
        try
        {
            var all = _categoryRepo.GetAll();
            using var dlg = new CategoryDialog(null, all);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

            _categoryRepo.Insert(dlg.Result);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "adding category", FindForm());
        }
    }

    private void EditSelected()
    {
        var cat = SelectedCategory;
        if (cat == null)
        {
            MessageBox.Show("Please select a category first.", "Edit Category", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var all = _categoryRepo.GetAll();
            using var dlg = new CategoryDialog(cat, all);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

            dlg.Result.Id = cat.Id;
            _categoryRepo.Update(dlg.Result);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "updating category", FindForm());
        }
    }

    private void DeleteSelected()
    {
        var cat = SelectedCategory;
        if (cat == null)
        {
            MessageBox.Show("Please select a category first.", "Delete Category", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            int count = _categoryRepo.GetProductCount(cat.Id);
            if (count > 0)
            {
                MessageBox.Show($"Cannot delete \"{cat.Name}\" because it contains {count} product(s).\nReassign or remove those products first.",
                    "Cannot Delete Category", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ConfirmationDialog.Show($"Delete category \"{cat.Name}\"?", "Delete Category") != DialogResult.OK)
                return;

            _categoryRepo.Delete(cat.Id);
            RefreshGrid();
        }
        catch (SqlException ex)
        {
            DatabaseConnection.ShowError(ex, "deleting category", FindForm());
        }
    }
}
