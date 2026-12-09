using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CoffeeShopPOS.Shared;

namespace CoffeeShopPOS.KitchenServer;

/// <summary>
/// Represents a single connected POS client managed by <see cref="KitchenServerEngine"/>.
/// </summary>
public sealed class ConnectedClient : IDisposable
{
    public string Id { get; }
    public string DisplayName { get; set; }
    public string RemoteEndpoint { get; }
    public DateTime ConnectedAt { get; } = DateTime.Now;
    public TcpClient TcpClient { get; }
    public NetworkStream Stream { get; }
    public SemaphoreSlim WriteLock { get; } = new(1, 1);

    public ConnectedClient(string id, TcpClient tcpClient)
    {
        Id = id;
        TcpClient = tcpClient;
        Stream = tcpClient.GetStream();
        RemoteEndpoint = tcpClient.Client.RemoteEndPoint?.ToString() ?? "Unknown";
        DisplayName = $"POS-{id}";
    }

    public string Summary => $"{DisplayName} ({RemoteEndpoint})";

    public void Dispose()
    {
        try { Stream.Close(); } catch (ObjectDisposedException) { }
        try { TcpClient.Close(); } catch (ObjectDisposedException) { }
        WriteLock.Dispose();
    }
}

/// <summary>
/// Represents an order ticket received over TCP from a POS terminal.
/// </summary>
public sealed record KitchenOrderTicket(
    string TransactionId,
    string Terminal,
    string OrderType,
    string ItemsSummary,
    decimal TotalAmount,
    string Status,
    DateTime ReceivedAt);

/// <summary>
/// Asynchronous multi-client TCP server for the Brew Haven Kitchen Display System.
/// Demonstrates TcpListener, AcceptTcpClientAsync, NetworkStream ReadAsync/WriteAsync,
/// UTF-8 message framing, CancellationTokenSource, lock-based synchronization of shared
/// connected-client collections, and robust network exception handling.
/// </summary>
public sealed class KitchenServerEngine : IDisposable
{
    private readonly object _clientsLock = new();
    private readonly Dictionary<string, ConnectedClient> _clients = new();

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoopTask;
    private int _clientSequence;
    private int _totalOrdersReceived;
    private int _totalMessagesProcessed;

    public bool IsRunning { get; private set; }
    public int Port { get; private set; }

    public int ConnectedClientCount
    {
        get
        {
            lock (_clientsLock)
            {
                return _clients.Count;
            }
        }
    }

    public int TotalOrdersReceived
    {
        get
        {
            lock (_clientsLock)
            {
                return _totalOrdersReceived;
            }
        }
    }

    public int TotalMessagesProcessed
    {
        get
        {
            lock (_clientsLock)
            {
                return _totalMessagesProcessed;
            }
        }
    }

    public event Action<string>? LogMessage;
    public event Action<string, bool>? StatusChanged;
    public event Action<IReadOnlyList<string>>? ClientsChanged;
    public event Action<KitchenOrderTicket>? OrderReceived;
    public event Action<string, string>? OrderStatusUpdated;

    /// <summary>
    /// Starts listening on the specified TCP port and launches the async accept loop.
    /// </summary>
    public void Start(int port)
    {
        if (IsRunning)
            throw new InvalidOperationException("Kitchen Server is already running.");

        if (port < 1 || port > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");

        Port = port;
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, port);

        try
        {
            _listener.Start();
            IsRunning = true;
            Log($"Server started and listening on port {port} (0.0.0.0:{port}).");
            StatusChanged?.Invoke($"Listening on port {port}", true);

            CancellationToken token = _cts.Token;
            _acceptLoopTask = Task.Run(() => AcceptClientsLoopAsync(token), token);
        }
        catch (SocketException ex)
        {
            CleanupListenerOnly();
            IsRunning = false;
            Log($"Failed to start server on port {port}: {ex.Message}");
            StatusChanged?.Invoke("Failed to start", false);
            throw;
        }
    }

    /// <summary>
    /// Gracefully stops the TCP listener, cancels active receive loops, and disconnects all clients.
    /// </summary>
    public async Task StopAsync()
    {
        if (!IsRunning && _listener == null)
            return;

        IsRunning = false;
        Log("Stopping Kitchen Server...");

        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Token source already disposed during shutdown.
        }

        CleanupListenerOnly();

        List<ConnectedClient> snapshot;
        lock (_clientsLock)
        {
            snapshot = _clients.Values.ToList();
            _clients.Clear();
        }

        foreach (ConnectedClient client in snapshot)
        {
            client.Dispose();
        }

        if (_acceptLoopTask != null)
        {
            try
            {
                await _acceptLoopTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
            catch (Exception ex)
            {
                Log($"Accept loop ended with notice: {ex.Message}");
            }
            _acceptLoopTask = null;
        }

        _cts?.Dispose();
        _cts = null;

        NotifyClientsChanged();
        Log("Server stopped gracefully. All client connections closed.");
        StatusChanged?.Invoke("Stopped", false);
    }

    /// <summary>
    /// Broadcasts a text announcement from the Kitchen Server to all connected POS clients.
    /// </summary>
    public async Task<int> BroadcastMessageAsync(string text, CancellationToken cancellationToken = default)
    {
        if (!IsRunning)
            throw new InvalidOperationException("Cannot broadcast while the server is stopped.");

        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Broadcast message cannot be empty.", nameof(text));

        var message = new NetworkMessage
        {
            Type = NetworkMessageType.Broadcast,
            Sender = "Kitchen Server",
            Content = text.Trim(),
            Timestamp = DateTime.Now
        };

        int sentCount = await BroadcastInternalAsync(message, cancellationToken).ConfigureAwait(false);
        Log($"Broadcast sent to {sentCount} client(s): \"{message.Content}\"");
        return sentCount;
    }

    /// <summary>
    /// Broadcasts an order preparation status update (e.g., Preparing, Ready) to all connected POS clients.
    /// </summary>
    public async Task<int> BroadcastOrderStatusAsync(
        string transactionId,
        string newStatus,
        string details = "",
        CancellationToken cancellationToken = default)
    {
        if (!IsRunning)
            throw new InvalidOperationException("Cannot send status update while the server is stopped.");

        var message = new NetworkMessage
        {
            Type = NetworkMessageType.OrderStatus,
            Sender = "Kitchen Server",
            TransactionId = transactionId,
            Status = newStatus,
            Content = string.IsNullOrWhiteSpace(details)
                ? $"Order {transactionId} is now {newStatus}."
                : details,
            Timestamp = DateTime.Now
        };

        int sentCount = await BroadcastInternalAsync(message, cancellationToken).ConfigureAwait(false);
        OrderStatusUpdated?.Invoke(transactionId, newStatus);
        Log($"Order {transactionId} marked '{newStatus}' -> notified {sentCount} client(s).");
        return sentCount;
    }

    private async Task AcceptClientsLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener != null)
        {
            try
            {
                TcpClient tcpClient = await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                int seq = Interlocked.Increment(ref _clientSequence);
                var client = new ConnectedClient(seq.ToString("D2"), tcpClient);

                lock (_clientsLock)
                {
                    _clients[client.Id] = client;
                }

                Log($"Client connected: {client.Summary}");
                NotifyClientsChanged();

                // Handle each client independently on its own background Task.
                _ = Task.Run(() => HandleClientAsync(client, token), token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex) when (!IsRunning || token.IsCancellationRequested)
            {
                Log($"Listener socket closed: {ex.SocketErrorCode}");
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"Error accepting client: {ex.Message}");
            }
        }
    }

    private async Task HandleClientAsync(ConnectedClient client, CancellationToken token)
    {
        var receiveBuffer = new StringBuilder();
        try
        {
            while (!token.IsCancellationRequested && client.TcpClient.Connected)
            {
                NetworkMessage? incoming = await MessageFraming
                    .ReceiveMessageAsync(client.Stream, receiveBuffer, token)
                    .ConfigureAwait(false);

                if (incoming == null)
                {
                    // Remote client closed the connection cleanly.
                    break;
                }

                lock (_clientsLock)
                {
                    _totalMessagesProcessed++;
                }

                await ProcessClientMessageAsync(client, incoming, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Server shutting down.
        }
        catch (IOException ex)
        {
            Log($"Connection lost with {client.DisplayName}: {ex.Message}");
        }
        catch (SocketException ex)
        {
            Log($"Socket error with {client.DisplayName}: {ex.Message}");
        }
        catch (JsonException ex)
        {
            Log($"Invalid message format from {client.DisplayName}: {ex.Message}");
        }
        catch (ObjectDisposedException)
        {
            // Stream closed during shutdown.
        }
        finally
        {
            RemoveClient(client);
        }
    }

    private async Task ProcessClientMessageAsync(
        ConnectedClient client,
        NetworkMessage message,
        CancellationToken token)
    {
        switch (message.Type)
        {
            case NetworkMessageType.Register:
                if (!string.IsNullOrWhiteSpace(message.Sender))
                {
                    lock (_clientsLock)
                    {
                        client.DisplayName = message.Sender.Trim();
                    }
                    NotifyClientsChanged();
                }

                Log($"Terminal registered: {client.Summary}");
                await SendToClientSafeAsync(client, new NetworkMessage
                {
                    Type = NetworkMessageType.Ack,
                    Sender = "Kitchen Server",
                    Content = $"Welcome {client.DisplayName}! Connected to Brew Haven Kitchen Server on port {Port}.",
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);
                break;

            case NetworkMessageType.Order:
                string txnId = string.IsNullOrWhiteSpace(message.TransactionId)
                    ? $"ORD-{DateTime.Now:HHmmss}"
                    : message.TransactionId;
                string terminal = string.IsNullOrWhiteSpace(message.Sender)
                    ? client.DisplayName
                    : message.Sender;

                lock (_clientsLock)
                {
                    _totalOrdersReceived++;
                }

                var ticket = new KitchenOrderTicket(
                    txnId,
                    terminal,
                    string.IsNullOrWhiteSpace(message.OrderType) ? "Dine-In" : message.OrderType,
                    string.IsNullOrWhiteSpace(message.ItemsSummary) ? message.Content : message.ItemsSummary,
                    message.TotalAmount,
                    "Pending",
                    DateTime.Now);

                Log($"Order received [{ticket.TransactionId}] from {ticket.Terminal} ({ticket.OrderType}): {ticket.ItemsSummary}");
                OrderReceived?.Invoke(ticket);

                // Confirm receipt back to the sending POS client.
                await SendToClientSafeAsync(client, new NetworkMessage
                {
                    Type = NetworkMessageType.Ack,
                    Sender = "Kitchen Server",
                    TransactionId = ticket.TransactionId,
                    Status = "Received",
                    Content = $"Kitchen received order {ticket.TransactionId} ({ticket.OrderType}).",
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);

                // Notify all connected terminals of the new order ticket status.
                await BroadcastInternalAsync(new NetworkMessage
                {
                    Type = NetworkMessageType.OrderStatus,
                    Sender = "Kitchen Server",
                    TransactionId = ticket.TransactionId,
                    OrderType = ticket.OrderType,
                    Status = "Pending",
                    Content = $"New order {ticket.TransactionId} from {ticket.Terminal} queued in kitchen.",
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);
                break;

            case NetworkMessageType.Chat:
                string senderName = string.IsNullOrWhiteSpace(message.Sender)
                    ? client.DisplayName
                    : message.Sender;
                Log($"Message from {senderName}: {message.Content}");

                // Echo/broadcast note to all connected POS clients.
                await BroadcastInternalAsync(new NetworkMessage
                {
                    Type = NetworkMessageType.Chat,
                    Sender = senderName,
                    Content = message.Content,
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);
                break;

            case NetworkMessageType.Ping:
                await SendToClientSafeAsync(client, new NetworkMessage
                {
                    Type = NetworkMessageType.Pong,
                    Sender = "Kitchen Server",
                    Content = $"Pong from Kitchen Server ({ConnectedClientCount} active terminal(s)).",
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);
                break;

            default:
                Log($"Received '{message.Type}' from {client.DisplayName}: {message.Content}");
                await SendToClientSafeAsync(client, new NetworkMessage
                {
                    Type = NetworkMessageType.Ack,
                    Sender = "Kitchen Server",
                    Content = $"Acknowledged: {message.Content}",
                    Timestamp = DateTime.Now
                }, token).ConfigureAwait(false);
                break;
        }
    }

    private async Task<int> BroadcastInternalAsync(NetworkMessage message, CancellationToken token)
    {
        List<ConnectedClient> snapshot;
        lock (_clientsLock)
        {
            snapshot = _clients.Values.ToList();
        }

        int delivered = 0;
        foreach (ConnectedClient client in snapshot)
        {
            if (await SendToClientSafeAsync(client, message, token).ConfigureAwait(false))
            {
                delivered++;
            }
        }
        return delivered;
    }

    private async Task<bool> SendToClientSafeAsync(
        ConnectedClient client,
        NetworkMessage message,
        CancellationToken token)
    {
        try
        {
            if (!client.TcpClient.Connected)
                return false;

            await MessageFraming.SendMessageAsync(client.Stream, message, client.WriteLock, token)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            Log($"Failed to send to {client.DisplayName}: {ex.Message}");
            return false;
        }
    }

    private void RemoveClient(ConnectedClient client)
    {
        bool removed;
        lock (_clientsLock)
        {
            removed = _clients.Remove(client.Id);
        }

        client.Dispose();

        if (removed)
        {
            Log($"Client disconnected: {client.Summary}");
            NotifyClientsChanged();
        }
    }

    private void NotifyClientsChanged()
    {
        List<string> list;
        lock (_clientsLock)
        {
            list = _clients.Values.Select(c => c.Summary).ToList();
        }
        ClientsChanged?.Invoke(list);
    }

    private void CleanupListenerOnly()
    {
        if (_listener != null)
        {
            try { _listener.Stop(); } catch (SocketException) { }
            _listener = null;
        }
    }

    private void Log(string text)
    {
        LogMessage?.Invoke($"[{DateTime.Now:HH:mm:ss}] {text}");
    }

    public void Dispose()
    {
        _cts?.Cancel();
        CleanupListenerOnly();
        lock (_clientsLock)
        {
            foreach (ConnectedClient client in _clients.Values)
            {
                client.Dispose();
            }
            _clients.Clear();
        }
        _cts?.Dispose();
    }
}
