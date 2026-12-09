using CoffeeShopPOS.Data;
using CoffeeShopPOS.Dialogs;
using CoffeeShopPOS.Forms;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.UserControls;

namespace CoffeeShopPOS;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (!DatabaseInitializer.EnsureDatabaseReady(out string dbMessage))
        {
            MessageBox.Show(
                $"Could not initialize the SQL Server database:\n\n{dbMessage}\n\n" +
                "Please ensure SQL Server / LocalDB is running or execute Database\\CoffeeShopPOS_Database.sql.",
                "Database Connection Warning",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        AppSession.RefreshSettings();

        if (args.Length > 0)
        {
            AppSession.CurrentCashier ??= SafeDefaultCashier();
            string target = Path.GetFileNameWithoutExtension(args[0].Trim()).ToLowerInvariant();
            switch (target)
            {
                case "login":
                case "loginform":
                    Application.Run(new LoginForm());
                    return;
                case "main":
                case "mainform":
                    if (AppSession.CurrentCashier != null)
                        Application.Run(new MainForm(AppSession.CurrentCashier));
                    else
                        Application.Run(new LoginForm());
                    return;
                case "dashboard":
                case "dashboardcontrol":
                    RunPage(new DashboardControl(), "Dashboard");
                    return;
                case "pos":
                case "poscontrol":
                    RunPage(new POSControl(), "POS / New Sale");
                    return;
                case "products":
                case "productscontrol":
                    RunPage(new ProductsControl(), "Products / Menu");
                    return;
                case "categories":
                case "categoriescontrol":
                    RunPage(new CategoriesControl(), "Categories");
                    return;
                case "sales":
                case "salescontrol":
                    RunPage(new SalesControl(), "Sales / Transactions");
                    return;
                case "receipt":
                case "receiptcontrol":
                    RunPage(new ReceiptControl(), "Billing / Receipt Preview");
                    return;
                case "analytics":
                case "analyticscontrol":
                    RunPage(new AnalyticsControl(), "Sales Analytics & Reports");
                    return;
                case "settings":
                case "settingscontrol":
                    RunPage(new SettingsControl(), "Settings");
                    return;
                case "productdialog":
                    Application.Run(new ProductDialog());
                    return;
                case "categorydialog":
                    Application.Run(new CategoryDialog(null, new CategoryRepository().GetAll()));
                    return;
                case "saledetailsdialog":
                    var firstSale = new SaleRepository().GetAllHeaders().FirstOrDefault();
                    if (firstSale != null)
                    {
                        var fullSale = new SaleRepository().GetByIdWithItems(firstSale.Id);
                        if (fullSale != null)
                            Application.Run(new SaleDetailsDialog(fullSale));
                    }
                    return;
            }
        }

        Application.Run(new LoginForm());
    }

    private static Models.Cashier? SafeDefaultCashier()
    {
        try
        {
            return new CashierRepository().GetFirstOrDefault();
        }
        catch (Exception ex)
        {
            DatabaseConnection.ShowError(ex, "loading default cashier");
            return null;
        }
    }

    private static void RunPage(UserControl page, string title)
    {
        var host = new Form
        {
            Text = $"Brew Haven POS — {title}",
            Size = new Size(1280, 800),
            MinimumSize = new Size(1024, 680),
            StartPosition = FormStartPosition.CenterScreen,
            WindowState = FormWindowState.Maximized,
            BackColor = ThemeManager.MainBackground
        };
        page.Dock = DockStyle.Fill;
        host.Controls.Add(page);
        Application.Run(host);
    }
}
