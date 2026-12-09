using System.Text.Json;

namespace CoffeeShopPOS.Shared;

/// <summary>
/// Message types exchanged between Brew Haven POS Clients and the Kitchen Display TCP Server.
/// </summary>
public static class NetworkMessageType
{
    public const string Register = "REGISTER";
    public const string Order = "ORDER";
    public const string OrderStatus = "ORDER_STATUS";
    public const string Chat = "CHAT";
    public const string Broadcast = "BROADCAST";
    public const string Ack = "ACK";
    public const string Error = "ERROR";
    public const string Ping = "PING";
    public const string Pong = "PONG";
}

/// <summary>
/// Structured DTO transmitted as UTF-8 newline-delimited JSON over TCP NetworkStream.
/// </summary>
public sealed class NetworkMessage
{
    public string Type { get; set; } = NetworkMessageType.Chat;
    public string Sender { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
    public string OrderType { get; set; } = string.Empty;
    public string ItemsSummary { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static NetworkMessage? FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        return JsonSerializer.Deserialize<NetworkMessage>(json, JsonOptions);
    }
}
