using System.Net.Sockets;
using CoffeeShopPOS.Helpers;
using CoffeeShopPOS.Network;
using CoffeeShopPOS.Shared;

namespace CoffeeShopPOS.UserControls;

/// <summary>
/// Windows Forms TCP Client GUI integrated into the Brew Haven POS application.
/// Connects to the Kitchen Display TCP Server, sends kitchen notes / order tickets,
/// receives live order status updates & broadcasts, and updates controls safely via InvokeRequired/BeginInvoke.
/// </summary>
public partial class KitchenNetworkControl : UserControl
{
    private readonly PosNetworkClient _client = AppSession.NetworkClient;

    private TextBox _hostBox = null!;
    private TextBox _portBox = null!;
    private TextBox _terminalBox = null!;
    private Button _connectButton = null!;
    private Button _disconnectButton = null!;
    private Label _statusBadge = null!;

    private TextBox _messageBox = null!;
    private Button _sendMessageButton = null!;
    private Button _pingButton = null!;
    private Button _sampleOrderButton = null!;

    private DataGridView _messagesGrid = null!;
    private ListBox _logList = null!;

    public KitchenNetworkControl()
    {
        InitializeComponent();
        Dock = DockStyle.Fill;
        BackColor = ThemeManager.MainBackground;
        Font = ThemeManager.BodyFont;
        Padding = new Padding(20);

        BuildLayout();
        LoadInitialState();
        SubscribeClientEvents();

        Disposed += (_, _) => UnsubscribeClientEvents();
    }

    private void BuildLayout()
    {
        // ───────────── Header ─────────────
        var title = new Label
        {
            Text = "📡 Kitchen Display Network (TCP Client)",
            Font = ThemeManager.HeaderFont,
            ForeColor = ThemeManager.MainText,
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 0, 0, 4)
        };
        var subtitle = new Label
        {
            Text = "Connect this POS terminal to the Kitchen Display TCP Server to transmit orders in real time and receive preparation updates.",
            Font = ThemeManager.SmallFont,
            ForeColor = ThemeManager.SecondaryText,
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 0, 0, 12)
        };

        // ───────────── Connection Card ─────────────
        var connCard = new Panel
        {
            Dock = DockStyle.Top,
            Height = 96,
            BackColor = ThemeManager.CardBackground,
            Padding = new Padding(16, 12, 16, 12)
        };
        connCard.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, connCard.Width - 1, connCard.Height - 1);
        };

        var hostLbl = new Label { Text = "Server IP / Host:", AutoSize = true, Location = new Point(16, 14), Font = ThemeManager.SmallFont, ForeColor = ThemeManager.SecondaryText };
        _hostBox = new TextBox { Location = new Point(16, 36), Size = new Size(155, 30), Text = _client.Host };
        ThemeManager.StyleTextBox(_hostBox);

        var portLbl = new Label { Text = "Port:", AutoSize = true, Location = new Point(186, 14), Font = ThemeManager.SmallFont, ForeColor = ThemeManager.SecondaryText };
        _portBox = new TextBox { Location = new Point(186, 36), Size = new Size(85, 30), Text = _client.Port.ToString() };
        ThemeManager.StyleTextBox(_portBox);

        var termLbl = new Label { Text = "Terminal / Cashier Name:", AutoSize = true, Location = new Point(286, 14), Font = ThemeManager.SmallFont, ForeColor = ThemeManager.SecondaryText };
        string defaultTerm = AppSession.CurrentCashier != null
            ? $"POS-{AppSession.CurrentCashier.Username}"
            : _client.TerminalName;
        _terminalBox = new TextBox { Location = new Point(286, 36), Size = new Size(175, 30), Text = _client.IsConnected ? _client.TerminalName : defaultTerm };
        ThemeManager.StyleTextBox(_terminalBox);

        _connectButton = new Button { Text = "🔌 Connect", Location = new Point(478, 34), Size = new Size(122, 34) };
        ThemeManager.StyleSuccessButton(_connectButton);
        _connectButton.Click += ConnectButton_Click;

        _disconnectButton = new Button { Text = "⏏ Disconnect", Location = new Point(610, 34), Size = new Size(128, 34) };
        ThemeManager.StyleDangerButton(_disconnectButton);
        _disconnectButton.Click += DisconnectButton_Click;

        _statusBadge = new Label
        {
            Text = "● Disconnected",
            Font = ThemeManager.BodyBoldFont,
            ForeColor = Color.White,
            BackColor = ThemeManager.Danger,
            AutoSize = false,
            Size = new Size(210, 34),
            TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(connCard.Width - 226, 34)
        };
        connCard.Resize += (_, _) => _statusBadge.Location = new Point(Math.Max(750, connCard.Width - 226), 34);

        connCard.Controls.AddRange(new Control[]
        {
            hostLbl, _hostBox, portLbl, _portBox, termLbl, _terminalBox,
            _connectButton, _disconnectButton, _statusBadge
        });

        var connSpacer = new Panel { Dock = DockStyle.Top, Height = 12 };

        // ───────────── Send Bar Card ─────────────
        var sendCard = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = ThemeManager.CardBackground,
            Padding = new Padding(16, 12, 16, 12)
        };
        sendCard.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, sendCard.Width - 1, sendCard.Height - 1);
        };

        var msgLbl = new Label
        {
            Text = "Kitchen Note / Message:",
            AutoSize = true,
            Location = new Point(16, 8),
            Font = ThemeManager.SmallFont,
            ForeColor = ThemeManager.SecondaryText
        };
        _messageBox = new TextBox
        {
            Location = new Point(16, 30),
            Size = new Size(440, 30),
            PlaceholderText = "Type a note for the kitchen or all POS terminals..."
        };
        ThemeManager.StyleTextBox(_messageBox);
        _messageBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && _sendMessageButton.Enabled)
            {
                e.SuppressKeyPress = true;
                _sendMessageButton.PerformClick();
            }
        };

        _sendMessageButton = new Button { Text = "📤 Send Message", Location = new Point(468, 28), Size = new Size(146, 34) };
        ThemeManager.StylePrimaryButton(_sendMessageButton);
        _sendMessageButton.Click += SendMessageButton_Click;

        _pingButton = new Button { Text = "📶 Ping Server", Location = new Point(624, 28), Size = new Size(124, 34) };
        ThemeManager.StyleSecondaryButton(_pingButton);
        _pingButton.Click += PingButton_Click;

        _sampleOrderButton = new Button { Text = "☕ Send Test Order", Location = new Point(758, 28), Size = new Size(154, 34) };
        ThemeManager.StyleSuccessButton(_sampleOrderButton);
        _sampleOrderButton.Click += SampleOrderButton_Click;

        sendCard.Controls.AddRange(new Control[]
        {
            msgLbl, _messageBox, _sendMessageButton, _pingButton, _sampleOrderButton
        });

        var sendSpacer = new Panel { Dock = DockStyle.Top, Height = 12 };

        // ───────────── Bottom Split: Responses Grid + Activity Log ─────────────
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // Left: Received Server Responses & Order Status Updates
        var msgCard = CreateSectionCard("📥 Live Kitchen Responses & Order Status Updates");
        _messagesGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false
        };
        ThemeManager.StyleDataGridView(_messagesGrid);
        _messagesGrid.Columns.Add("Time", "Time");
        _messagesGrid.Columns.Add("Type", "Type");
        _messagesGrid.Columns.Add("Sender", "From");
        _messagesGrid.Columns.Add("TxnId", "Order #");
        _messagesGrid.Columns.Add("Status", "Status");
        _messagesGrid.Columns.Add("Content", "Message");
        _messagesGrid.Columns["Time"]!.FillWeight = 65;
        _messagesGrid.Columns["Type"]!.FillWeight = 75;
        _messagesGrid.Columns["Sender"]!.FillWeight = 85;
        _messagesGrid.Columns["TxnId"]!.FillWeight = 80;
        _messagesGrid.Columns["Status"]!.FillWeight = 70;
        _messagesGrid.Columns["Content"]!.FillWeight = 185;
        msgCard.Controls.Add(_messagesGrid);
        msgCard.Controls.SetChildIndex(_messagesGrid, 0);

        // Right: Connection Activity Log
        var logCard = CreateSectionCard("📜 Client Network Activity Log");
        _logList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Consolas", 9F),
            IntegralHeight = false
        };
        logCard.Controls.Add(_logList);
        logCard.Controls.SetChildIndex(_logList, 0);

        split.Controls.Add(msgCard, 0, 0);
        split.Controls.Add(logCard, 1, 0);

        // Dock order: Fill first, then Top controls in reverse order.
        Controls.Add(split);
        Controls.Add(sendSpacer);
        Controls.Add(sendCard);
        Controls.Add(connSpacer);
        Controls.Add(connCard);
        Controls.Add(subtitle);
        Controls.Add(title);
    }

    private void LoadInitialState()
    {
        UpdateConnectionUi(_client.IsConnected, _client.StatusText);

        foreach (NetworkMessage msg in _client.GetMessageHistory())
        {
            AppendMessageRow(msg, insertAtTop: false);
        }

        foreach (string log in _client.GetLogHistory())
        {
            _logList.Items.Add(log);
        }
        if (_logList.Items.Count > 0)
            _logList.TopIndex = _logList.Items.Count - 1;
    }

    private void SubscribeClientEvents()
    {
        _client.ConnectionStateChanged += Client_ConnectionStateChanged;
        _client.MessageReceived += Client_MessageReceived;
        _client.LogAdded += Client_LogAdded;
    }

    private void UnsubscribeClientEvents()
    {
        _client.ConnectionStateChanged -= Client_ConnectionStateChanged;
        _client.MessageReceived -= Client_MessageReceived;
        _client.LogAdded -= Client_LogAdded;
    }

    private void Client_ConnectionStateChanged(bool connected, string statusText)
    {
        RunOnUiThread(() => UpdateConnectionUi(connected, statusText));
    }

    private void Client_MessageReceived(NetworkMessage message)
    {
        RunOnUiThread(() => AppendMessageRow(message, insertAtTop: true));
    }

    private void Client_LogAdded(string entry)
    {
        RunOnUiThread(() =>
        {
            _logList.Items.Add(entry);
            if (_logList.Items.Count > 0)
                _logList.TopIndex = _logList.Items.Count - 1;
        });
    }

    private async void ConnectButton_Click(object? sender, EventArgs e)
    {
        if (_client.IsConnected)
        {
            MessageBox.Show(FindForm(), "This POS terminal is already connected to the Kitchen Server.",
                "Already Connected", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string host = _hostBox.Text.Trim();
        if (string.IsNullOrEmpty(host))
        {
            MessageBox.Show(FindForm(), "Please enter a valid Server IP Address or Hostname (e.g., 127.0.0.1).",
                "Invalid Server Address", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _hostBox.Focus();
            return;
        }

        if (!int.TryParse(_portBox.Text.Trim(), out int port) || port < 1 || port > 65535)
        {
            MessageBox.Show(FindForm(), "Please enter a valid TCP Port number between 1 and 65535 (e.g., 5050).",
                "Invalid Port Number", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _portBox.Focus();
            return;
        }

        string terminalName = string.IsNullOrWhiteSpace(_terminalBox.Text)
            ? "POS-Terminal"
            : _terminalBox.Text.Trim();

        _connectButton.Enabled = false;
        try
        {
            await _client.ConnectAsync(host, port, terminalName);
        }
        catch (SocketException ex)
        {
            MessageBox.Show(FindForm(),
                $"Could not connect to Kitchen Server at {host}:{port}.\n" +
                $"Make sure CoffeeShopPOS.KitchenServer is running and listening on port {port}.\n\nDetails: {ex.Message}",
                "Connection Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            UpdateConnectionUi(false, "Connection Failed");
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Connection error:\n{ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            UpdateConnectionUi(false, "Connection Failed");
        }
    }

    private async void DisconnectButton_Click(object? sender, EventArgs e)
    {
        _disconnectButton.Enabled = false;
        try
        {
            await _client.DisconnectAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Error disconnecting:\n{ex.Message}",
                "Disconnect Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void SendMessageButton_Click(object? sender, EventArgs e)
    {
        if (!_client.IsConnected)
        {
            MessageBox.Show(FindForm(), "Connect to the Kitchen Server before sending a message.",
                "Not Connected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string text = _messageBox.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            MessageBox.Show(FindForm(), "Please enter a message to send to the kitchen.",
                "Empty Message", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _messageBox.Focus();
            return;
        }

        _sendMessageButton.Enabled = false;
        try
        {
            await _client.SendChatAsync(text);
            _messageBox.Clear();
            _messageBox.Focus();
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
        {
            MessageBox.Show(FindForm(), $"Failed to send message:\n{ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _sendMessageButton.Enabled = _client.IsConnected;
        }
    }

    private async void PingButton_Click(object? sender, EventArgs e)
    {
        if (!_client.IsConnected)
        {
            MessageBox.Show(FindForm(), "Connect to the Kitchen Server first.",
                "Not Connected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            await _client.SendPingAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Ping failed:\n{ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void SampleOrderButton_Click(object? sender, EventArgs e)
    {
        if (!_client.IsConnected)
        {
            MessageBox.Show(FindForm(), "Connect to the Kitchen Server first.",
                "Not Connected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            string txnId = $"TEST-{DateTime.Now:HHmmss}";
            await _client.SendOrderAsync(
                txnId,
                "Dine In",
                "1x Caffe Latte, 1x Butter Croissant",
                8.25m);
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Failed to send test order:\n{ex.Message}",
                "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UpdateConnectionUi(bool connected, string statusText)
    {
        _statusBadge.Text = $"● {statusText}";
        _statusBadge.BackColor = connected ? ThemeManager.Success : ThemeManager.Danger;

        _hostBox.Enabled = !connected;
        _portBox.Enabled = !connected;
        _terminalBox.Enabled = !connected;
        _connectButton.Enabled = !connected;
        _disconnectButton.Enabled = connected;

        _messageBox.Enabled = connected;
        _sendMessageButton.Enabled = connected;
        _pingButton.Enabled = connected;
        _sampleOrderButton.Enabled = connected;
    }

    private void AppendMessageRow(NetworkMessage msg, bool insertAtTop)
    {
        object[] values =
        {
            msg.Timestamp.ToString("HH:mm:ss"),
            msg.Type,
            msg.Sender,
            string.IsNullOrEmpty(msg.TransactionId) ? "—" : msg.TransactionId,
            string.IsNullOrEmpty(msg.Status) ? "—" : msg.Status,
            msg.Content
        };

        if (insertAtTop)
            _messagesGrid.Rows.Insert(0, values);
        else
            _messagesGrid.Rows.Add(values);
    }

    /// <summary>
    /// Thread-safe UI marshaling helper using InvokeRequired and BeginInvoke.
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
                // Control already disposed when switching pages.
            }
            catch (InvalidOperationException)
            {
                // Handle not created or already destroyed.
            }
            return;
        }

        action();
    }

    private static Panel CreateSectionCard(string title)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeManager.CardBackground,
            Margin = new Padding(4),
            Padding = new Padding(1)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeManager.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var header = new Label
        {
            Text = "  " + title,
            Dock = DockStyle.Top,
            Height = 36,
            Font = ThemeManager.BodyBoldFont,
            ForeColor = ThemeManager.MainText,
            BackColor = Color.FromArgb(245, 240, 234),
            TextAlign = ContentAlignment.MiddleLeft
        };
        card.Controls.Add(header);
        return card;
    }
}
