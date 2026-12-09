using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CoffeeShopPOS.Shared;

namespace CoffeeShopPOS.Network;

/// <summary>
/// Asynchronous TCP Client integrated into the Brew Haven POS application.
/// Connects to the Kitchen Display TCP Server using TcpClient, ConnectAsync,
/// NetworkStream ReadAsync/WriteAsync, UTF-8 framing, CancellationTokenSource,
/// and thread-safe state/history synchronization.
/// </summary>
public sealed class PosNetworkClient : IDisposable
{
    private readonly object _stateLock = new();
    private readonly List<string> _logHistory = new();
    private readonly List<NetworkMessage> _messageHistory = new();

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private SemaphoreSlim _writeLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _receiveLoopTask;

    public bool IsConnected
    {
        get
        {
            lock (_stateLock)
            {
                return _tcpClient?.Connected == true && _stream != null;
            }
        }
    }

    public string Host { get; private set; } = MessageFraming.DefaultHost;
    public int Port { get; private set; } = MessageFraming.DefaultPort;
    public string TerminalName { get; private set; } = "POS-Terminal";
    public string StatusText { get; private set; } = "Disconnected";

    public event Action<bool, string>? ConnectionStateChanged;
    public event Action<NetworkMessage>? MessageReceived;
    public event Action<string>? LogAdded;

    public IReadOnlyList<string> GetLogHistory()
    {
        lock (_stateLock)
        {
            return _logHistory.ToList();
        }
    }

    public IReadOnlyList<NetworkMessage> GetMessageHistory()
    {
        lock (_stateLock)
        {
            return _messageHistory.ToList();
        }
    }

    /// <summary>
    /// Establishes an asynchronous TCP connection to the Kitchen Display Server and starts the continuous receive loop.
    /// </summary>
    public async Task ConnectAsync(string host, int port, string terminalName, CancellationToken cancellationToken = default)
    {
        if (IsConnected)
            throw new InvalidOperationException("Already connected to the Kitchen Server.");

        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Server IP address / host cannot be empty.", nameof(host));

        if (port < 1 || port > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port number must be between 1 and 65535.");

        Host = host.Trim();
        Port = port;
        TerminalName = string.IsNullOrWhiteSpace(terminalName) ? "POS-Terminal" : terminalName.Trim();

        UpdateStatus(false, $"Connecting to {Host}:{Port}...");
        AddLog($"Connecting to Kitchen Server at {Host}:{Port} as '{TerminalName}'...");

        var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await client.ConnectAsync(Host, Port, timeoutCts.Token).ConfigureAwait(false);
            NetworkStream stream = client.GetStream();

            lock (_stateLock)
            {
                _tcpClient = client;
                _stream = stream;
                _writeLock.Dispose();
                _writeLock = new SemaphoreSlim(1, 1);
                _cts?.Dispose();
                _cts = new CancellationTokenSource();
            }

            UpdateStatus(true, $"Connected to {Host}:{Port}");
            AddLog($"Connected successfully to {Host}:{Port}.");

            CancellationToken loopToken = _cts.Token;
            _receiveLoopTask = Task.Run(() => ReceiveLoopAsync(stream, loopToken), loopToken);

            // Register terminal display name with the Kitchen Server.
            await SendRawAsync(new NetworkMessage
            {
                Type = NetworkMessageType.Register,
                Sender = TerminalName,
                Content = $"{TerminalName} connected.",
                Timestamp = DateTime.Now
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            client.Dispose();
            UpdateStatus(false, "Connection Timed Out");
            AddLog($"Connection to {Host}:{Port} timed out or was cancelled.");
            throw new SocketException((int)SocketError.TimedOut);
        }
        catch (SocketException ex)
        {
            client.Dispose();
            UpdateStatus(false, "Connection Failed");
            AddLog($"Connection failed ({ex.SocketErrorCode}): {ex.Message}");
            throw;
        }
        catch (Exception ex)
        {
            client.Dispose();
            UpdateStatus(false, "Connection Failed");
            AddLog($"Unexpected connection error: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// Gracefully disconnects from the Kitchen Server and cancels the background receive loop.
    /// </summary>
    public async Task DisconnectAsync()
    {
        CancellationTokenSource? cts;
        Task? loopTask;

        lock (_stateLock)
        {
            if (_tcpClient == null && _stream == null)
            {
                StatusText = "Disconnected";
                return;
            }

            cts = _cts;
            _cts = null;
            loopTask = _receiveLoopTask;
            _receiveLoopTask = null;
        }

        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        CloseSocketResources();

        if (loopTask != null)
        {
            try
            {
                await loopTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during disconnect.
            }
            catch (Exception ex)
            {
                AddLog($"Receive loop closed with notice: {ex.Message}");
            }
        }

        cts?.Dispose();
        UpdateStatus(false, "Disconnected");
        AddLog("Disconnected from Kitchen Server.");
    }

    /// <summary>
    /// Transmits a completed POS order ticket to the Kitchen Display Server.
    /// </summary>
    public async Task SendOrderAsync(
        string transactionId,
        string orderType,
        string itemsSummary,
        decimal totalAmount,
        CancellationToken cancellationToken = default)
    {
        EnsureConnected();

        var msg = new NetworkMessage
        {
            Type = NetworkMessageType.Order,
            Sender = TerminalName,
            TransactionId = transactionId,
            OrderType = orderType,
            ItemsSummary = itemsSummary,
            TotalAmount = totalAmount,
            Status = "Sent",
            Content = $"Order {transactionId} ({orderType}): {itemsSummary}",
            Timestamp = DateTime.Now
        };

        await SendRawAsync(msg, cancellationToken).ConfigureAwait(false);
        AddLog($"Order sent -> [{transactionId}] ({orderType}): {itemsSummary}");
    }

    /// <summary>
    /// Sends a custom note or message to the Kitchen Display Server.
    /// </summary>
    public async Task SendChatAsync(string text, CancellationToken cancellationToken = default)
    {
        EnsureConnected();

        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Message cannot be empty.", nameof(text));

        var msg = new NetworkMessage
        {
            Type = NetworkMessageType.Chat,
            Sender = TerminalName,
            Content = text.Trim(),
            Timestamp = DateTime.Now
        };

        await SendRawAsync(msg, cancellationToken).ConfigureAwait(false);
        AddLog($"Message sent -> \"{msg.Content}\"");
    }

    /// <summary>
    /// Sends a lightweight health-check ping to the Kitchen Display Server.
    /// </summary>
    public async Task SendPingAsync(CancellationToken cancellationToken = default)
    {
        EnsureConnected();

        var msg = new NetworkMessage
        {
            Type = NetworkMessageType.Ping,
            Sender = TerminalName,
            Content = "Ping",
            Timestamp = DateTime.Now
        };

        await SendRawAsync(msg, cancellationToken).ConfigureAwait(false);
        AddLog("Ping sent to Kitchen Server.");
    }

    private async Task SendRawAsync(NetworkMessage message, CancellationToken cancellationToken)
    {
        NetworkStream? stream;
        SemaphoreSlim writeLock;
        lock (_stateLock)
        {
            stream = _stream;
            writeLock = _writeLock;
        }

        if (stream == null)
            throw new InvalidOperationException("Not connected to the Kitchen Server.");

        try
        {
            await MessageFraming.SendMessageAsync(stream, message, writeLock, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            AddLog($"Send failed (connection lost): {ex.Message}");
            CloseSocketResources();
            UpdateStatus(false, "Disconnected (Connection Lost)");
            throw;
        }
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken token)
    {
        var receiveBuffer = new StringBuilder();
        try
        {
            while (!token.IsCancellationRequested)
            {
                NetworkMessage? incoming = await MessageFraming
                    .ReceiveMessageAsync(stream, receiveBuffer, token)
                    .ConfigureAwait(false);

                if (incoming == null)
                {
                    AddLog("Kitchen Server closed the connection.");
                    break;
                }

                lock (_stateLock)
                {
                    _messageHistory.Insert(0, incoming);
                    if (_messageHistory.Count > 200)
                        _messageHistory.RemoveAt(_messageHistory.Count - 1);
                }

                AddLog($"Received [{incoming.Type}] from {incoming.Sender}: {incoming.Content}");
                MessageReceived?.Invoke(incoming);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal client-initiated disconnect.
        }
        catch (IOException ex)
        {
            AddLog($"Network I/O error: {ex.Message}");
        }
        catch (SocketException ex)
        {
            AddLog($"Socket error: {ex.Message}");
        }
        catch (JsonException ex)
        {
            AddLog($"Malformed server payload: {ex.Message}");
        }
        catch (ObjectDisposedException)
        {
            // Stream closed during disconnect.
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                CloseSocketResources();
                UpdateStatus(false, "Disconnected");
            }
        }
    }

    private void EnsureConnected()
    {
        if (!IsConnected)
            throw new InvalidOperationException("Not connected to the Kitchen Server. Connect first.");
    }

    private void CloseSocketResources()
    {
        lock (_stateLock)
        {
            if (_stream != null)
            {
                try { _stream.Close(); } catch (ObjectDisposedException) { }
                _stream = null;
            }
            if (_tcpClient != null)
            {
                try { _tcpClient.Close(); } catch (ObjectDisposedException) { }
                _tcpClient = null;
            }
        }
    }

    private void UpdateStatus(bool connected, string status)
    {
        StatusText = status;
        ConnectionStateChanged?.Invoke(connected, status);
    }

    private void AddLog(string message)
    {
        string entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_stateLock)
        {
            _logHistory.Add(entry);
            if (_logHistory.Count > 300)
                _logHistory.RemoveAt(0);
        }
        LogAdded?.Invoke(entry);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        CloseSocketResources();
        _cts?.Dispose();
        _writeLock.Dispose();
    }
}
