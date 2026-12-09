using System.Net.Sockets;
using CoffeeShopPOS.Shared;

namespace CoffeeShopPOS.KitchenServer;

/// <summary>
/// Windows Forms GUI for the Brew Haven Kitchen Display TCP Server.
/// Uses InvokeRequired / Invoke / BeginInvoke for thread-safe UI updates from background network tasks.
/// </summary>
public partial class KitchenServerForm : Form
{
    private static readonly Color HeaderDark = Color.FromArgb(43, 33, 24);
    private static readonly Color MainBg = Color.FromArgb(248, 245, 241);
    private static readonly Color CardBg = Color.White;
    private static readonly Color PrimaryCoffee = Color.FromArgb(111, 78, 55);
    private static readonly Color AccentGold = Color.FromArgb(212, 165, 116);
    private static readonly Color SuccessGreen = Color.FromArgb(46, 125, 50);
    private static readonly Color DangerRed = Color.FromArgb(198, 40, 40);
    private static readonly Color WarningAmber = Color.FromArgb(230, 126, 34);
    private static readonly Color BorderColor = Color.FromArgb(224, 214, 204);

    private readonly KitchenServerEngine _server = new();

    private TextBox _portBox = null!;
    private Button _startButton = null!;
    private Button _stopButton = null!;
    private Label _statusBadge = null!;
    private Label _clientsCountLabel = null!;
    private Label _ordersCountLabel = null!;

    private ListBox _clientsList = null!;
    private DataGridView _ordersGrid = null!;
    private Button _preparingButton = null!;
    private Button _readyButton = null!;

    private TextBox _broadcastBox = null!;
    private Button _broadcastButton = null!;
    private ListBox _logList = null!;
    private Button _clearLogButton = null!;

    private bool _isClosing;

    public KitchenServerForm()
    {
        InitializeComponent();
        BackColor = MainBg;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);

        BuildLayout();
        WireServerEvents();
        UpdateControlStates(false);

        FormClosing += KitchenServerForm_FormClosing;
    }

    private void BuildLayout()
    {
        // ───────────── Top Header Bar ─────────────
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = HeaderDark,
            Padding = new Padding(20, 12, 20, 12)
        };

        var titleLabel = new Label
        {
            Text = "☕ Brew Haven – Kitchen Display TCP Server",
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = AccentGold,
            AutoSize = true,
            Location = new Point(20, 12)
        };
        var subtitleLabel = new Label
        {
            Text = "Multi-Client Asynchronous TCP Server • Receives Live POS Orders & Broadcasts Status Updates",
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = Color.FromArgb(220, 210, 200),
            AutoSize = true,
            Location = new Point(22, 44)
        };

        _statusBadge = new Label
        {
            Text = "● Stopped",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = DangerRed,
            AutoSize = false,
            Size = new Size(210, 34),
            TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 230, 20)
        };
        header.Resize += (_, _) => _statusBadge.Location = new Point(header.Width - 230, 20);
        header.Controls.AddRange(new Control[] { titleLabel, subtitleLabel, _statusBadge });

        // ───────────── Control Toolbar ─────────────
        var toolbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = CardBg,
            Padding = new Padding(20, 12, 20, 12)
        };
        toolbar.Paint += (s, e) =>
        {
            using var pen = new Pen(BorderColor);
            e.Graphics.DrawLine(pen, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1);
        };

        var portLabel = new Label
        {
            Text = "TCP Port:",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 20)
        };
        _portBox = new TextBox
        {
            Text = MessageFraming.DefaultPort.ToString(),
            Font = new Font("Segoe UI", 10F),
            Size = new Size(90, 28),
            Location = new Point(95, 17)
        };

        _startButton = CreateButton("▶ Start Server", SuccessGreen, new Size(138, 36), new Point(200, 14));
        _startButton.Click += StartButton_Click;

        _stopButton = CreateButton("■ Stop Server", DangerRed, new Size(134, 36), new Point(348, 14));
        _stopButton.Click += StopButton_Click;

        _clientsCountLabel = new Label
        {
            Text = "Connected Terminals: 0",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = PrimaryCoffee,
            AutoSize = true,
            Location = new Point(510, 21)
        };

        _ordersCountLabel = new Label
        {
            Text = "Orders Received: 0",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = SuccessGreen,
            AutoSize = true,
            Location = new Point(710, 21)
        };

        toolbar.Controls.AddRange(new Control[]
        {
            portLabel, _portBox, _startButton, _stopButton, _clientsCountLabel, _ordersCountLabel
        });

        // ───────────── Main Split Layout ─────────────
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(16)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68F));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 58F));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));

        // 1. Live Orders Panel (Top-Left)
        var ordersCard = CreateCard("🍽️ Live Incoming POS Orders");
        var ordersActionBar = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8, 6, 8, 6) };
        _preparingButton = CreateButton("🔥 Mark Preparing", WarningAmber, new Size(155, 34), new Point(8, 7));
        _preparingButton.Click += async (_, _) => await UpdateSelectedOrderStatusAsync("Preparing");
        _readyButton = CreateButton("✅ Mark Ready", SuccessGreen, new Size(140, 34), new Point(172, 7));
        _readyButton.Click += async (_, _) => await UpdateSelectedOrderStatusAsync("Ready");
        ordersActionBar.Controls.AddRange(new Control[] { _preparingButton, _readyButton });

        _ordersGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            RowHeadersVisible = false
        };
        _ordersGrid.Columns.Add("TxnId", "Txn #");
        _ordersGrid.Columns.Add("Terminal", "Terminal");
        _ordersGrid.Columns.Add("OrderType", "Type");
        _ordersGrid.Columns.Add("Items", "Order Items");
        _ordersGrid.Columns.Add("Total", "Total");
        _ordersGrid.Columns.Add("Status", "Status");
        _ordersGrid.Columns.Add("Time", "Received");
        _ordersGrid.Columns["Items"]!.FillWeight = 180;
        _ordersGrid.Columns["TxnId"]!.FillWeight = 90;

        ordersCard.Controls.Add(_ordersGrid);
        ordersCard.Controls.Add(ordersActionBar);
        ordersCard.Controls.SetChildIndex(_ordersGrid, 0);

        // 2. Connected Clients Panel (Top-Right)
        var clientsCard = CreateCard("🖥️ Connected POS Terminals");
        _clientsList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.5F),
            IntegralHeight = false
        };
        clientsCard.Controls.Add(_clientsList);
        clientsCard.Controls.SetChildIndex(_clientsList, 0);

        // 3. Server Activity Log (Bottom-Left)
        var logCard = CreateCard("📜 Server Network Activity Log");
        var logHeaderBar = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(8, 4, 8, 4) };
        _clearLogButton = CreateButton("Clear Log", Color.FromArgb(120, 110, 100), new Size(100, 30), new Point(8, 5));
        _clearLogButton.Click += (_, _) => _logList.Items.Clear();
        logHeaderBar.Controls.Add(_clearLogButton);

        _logList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Consolas", 9F),
            IntegralHeight = false
        };
        logCard.Controls.Add(_logList);
        logCard.Controls.Add(logHeaderBar);
        logCard.Controls.SetChildIndex(_logList, 0);

        // 4. Broadcast Panel (Bottom-Right)
        var broadcastCard = CreateCard("📢 Broadcast to All Terminals");
        var broadcastInner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        var hintLbl = new Label
        {
            Text = "Send an announcement to all connected POS cashiers (e.g., item out of stock, rush alert):",
            Dock = DockStyle.Top,
            Height = 42,
            ForeColor = Color.FromArgb(100, 90, 80)
        };
        _broadcastBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            Font = new Font("Segoe UI", 10F),
            PlaceholderText = "Type broadcast announcement here..."
        };
        var broadcastBtnWrap = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 8, 0, 0) };
        _broadcastButton = CreateButton("📢 Send Broadcast", PrimaryCoffee, new Size(180, 36), new Point(0, 8));
        _broadcastButton.Dock = DockStyle.Fill;
        _broadcastButton.Click += BroadcastButton_Click;
        broadcastBtnWrap.Controls.Add(_broadcastButton);

        broadcastInner.Controls.Add(_broadcastBox);
        broadcastInner.Controls.Add(broadcastBtnWrap);
        broadcastInner.Controls.Add(hintLbl);
        broadcastCard.Controls.Add(broadcastInner);
        broadcastCard.Controls.SetChildIndex(broadcastInner, 0);

        body.Controls.Add(ordersCard, 0, 0);
        body.Controls.Add(clientsCard, 1, 0);
        body.Controls.Add(logCard, 0, 1);
        body.Controls.Add(broadcastCard, 1, 1);

        Controls.Add(body);
        Controls.Add(toolbar);
        Controls.Add(header);
    }

    private void WireServerEvents()
    {
        _server.LogMessage += msg => RunOnUiThread(() =>
        {
            _logList.Items.Add(msg);
            if (_logList.Items.Count > 0)
                _logList.TopIndex = _logList.Items.Count - 1;
        });

        _server.StatusChanged += (statusText, isRunning) => RunOnUiThread(() =>
        {
            _statusBadge.Text = isRunning ? $"● {statusText}" : $"● {statusText}";
            _statusBadge.BackColor = isRunning ? SuccessGreen : DangerRed;
            UpdateControlStates(isRunning);
        });

        _server.ClientsChanged += clients => RunOnUiThread(() =>
        {
            _clientsList.BeginUpdate();
            _clientsList.Items.Clear();
            foreach (string client in clients)
            {
                _clientsList.Items.Add(client);
            }
            _clientsList.EndUpdate();
            _clientsCountLabel.Text = $"Connected Terminals: {clients.Count}";
        });

        _server.OrderReceived += ticket => RunOnUiThread(() =>
        {
            _ordersGrid.Rows.Insert(
                0,
                ticket.TransactionId,
                ticket.Terminal,
                ticket.OrderType,
                ticket.ItemsSummary,
                $"${ticket.TotalAmount:N2}",
                ticket.Status,
                ticket.ReceivedAt.ToString("HH:mm:ss"));

            _ordersCountLabel.Text = $"Orders Received: {_server.TotalOrdersReceived}";
        });

        _server.OrderStatusUpdated += (txnId, newStatus) => RunOnUiThread(() =>
        {
            foreach (DataGridViewRow row in _ordersGrid.Rows)
            {
                if (string.Equals(row.Cells["TxnId"].Value?.ToString(), txnId, StringComparison.OrdinalIgnoreCase))
                {
                    row.Cells["Status"].Value = newStatus;
                    break;
                }
            }
        });
    }

    private void StartButton_Click(object? sender, EventArgs e)
    {
        if (_server.IsRunning)
        {
            MessageBox.Show("The Kitchen Server is already running.", "Server Running",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!int.TryParse(_portBox.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            MessageBox.Show("Please enter a valid TCP port number between 1024 and 65535 (e.g., 5050).",
                "Invalid Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _portBox.Focus();
            return;
        }

        try
        {
            _server.Start(port);
        }
        catch (SocketException ex)
        {
            MessageBox.Show(
                $"Could not start TCP server on port {port}.\nThe port may already be in use.\n\nDetails: {ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Unexpected error starting server:\n{ex.Message}",
                "Server Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void StopButton_Click(object? sender, EventArgs e)
    {
        _stopButton.Enabled = false;
        try
        {
            await _server.StopAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error stopping server:\n{ex.Message}",
                "Server Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void BroadcastButton_Click(object? sender, EventArgs e)
    {
        if (!_server.IsRunning)
        {
            MessageBox.Show("Start the Kitchen Server before broadcasting a message.",
                "Server Stopped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string text = _broadcastBox.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            MessageBox.Show("Please enter a broadcast message to send.",
                "Empty Message", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _broadcastBox.Focus();
            return;
        }

        _broadcastButton.Enabled = false;
        try
        {
            int delivered = await _server.BroadcastMessageAsync(text);
            _broadcastBox.Clear();
            if (delivered == 0)
            {
                MessageBox.Show("Broadcast logged, but no POS clients are currently connected.",
                    "No Clients Connected", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to broadcast message:\n{ex.Message}",
                "Broadcast Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _broadcastButton.Enabled = _server.IsRunning;
        }
    }

    private async Task UpdateSelectedOrderStatusAsync(string newStatus)
    {
        if (!_server.IsRunning)
        {
            MessageBox.Show("Start the Kitchen Server first.", "Server Stopped",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_ordersGrid.SelectedRows.Count == 0)
        {
            MessageBox.Show("Please select an order from the list first.", "No Order Selected",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string txnId = _ordersGrid.SelectedRows[0].Cells["TxnId"].Value?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(txnId))
            return;

        try
        {
            await _server.BroadcastOrderStatusAsync(txnId, newStatus);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to broadcast order status:\n{ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void KitchenServerForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_isClosing)
            return;

        if (_server.IsRunning)
        {
            e.Cancel = true;
            _isClosing = true;
            try
            {
                await _server.StopAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error stopping server on close: {ex.Message}");
            }
            _server.Dispose();
            Close();
        }
        else
        {
            _server.Dispose();
        }
    }

    private void UpdateControlStates(bool isRunning)
    {
        _startButton.Enabled = !isRunning;
        _portBox.Enabled = !isRunning;
        _stopButton.Enabled = isRunning;
        _broadcastButton.Enabled = isRunning;
        _preparingButton.Enabled = isRunning;
        _readyButton.Enabled = isRunning;
    }

    /// <summary>
    /// Thread-safe UI marshaling helper using InvokeRequired and BeginInvoke/Invoke.
    /// </summary>
    private void RunOnUiThread(Action action)
    {
        if (IsDisposed || Disposing)
            return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (ObjectDisposedException)
            {
                // Form already closing.
            }
            catch (InvalidOperationException)
            {
                // Window handle not yet created or already destroyed.
            }
            return;
        }

        action();
    }

    private static Panel CreateCard(string title)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = CardBg,
            Margin = new Padding(6),
            Padding = new Padding(1)
        };
        card.Paint += (s, e) =>
        {
            using var pen = new Pen(BorderColor);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var header = new Label
        {
            Text = "  " + title,
            Dock = DockStyle.Top,
            Height = 36,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = HeaderDark,
            BackColor = Color.FromArgb(245, 240, 234),
            TextAlign = ContentAlignment.MiddleLeft
        };
        card.Controls.Add(header);
        return card;
    }

    private static Button CreateButton(string text, Color backColor, Size size, Point location)
    {
        return new Button
        {
            Text = text,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Size = size,
            Location = location,
            Cursor = Cursors.Hand,
            FlatAppearance = { BorderSize = 0 }
        };
    }
}
