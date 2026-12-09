using System.Net.Sockets;
using System.Text;

namespace CoffeeShopPOS.Shared;

/// <summary>
/// Handles UTF-8 encoding/decoding and newline-delimited message framing over a TCP NetworkStream.
/// Ensures individual messages are cleanly separated within the continuous TCP byte stream and
/// prevents concurrent writes from interleaving.
/// </summary>
public static class MessageFraming
{
    public const int DefaultPort = 5050;
    public const string DefaultHost = "127.0.0.1";
    private const int BufferSize = 4096;

    /// <summary>
    /// Serializes a <see cref="NetworkMessage"/> to UTF-8 bytes terminated by '\n' and writes it
    /// asynchronously to the <see cref="NetworkStream"/> under a per-connection write lock.
    /// </summary>
    public static async Task SendMessageAsync(
        NetworkStream stream,
        NetworkMessage message,
        SemaphoreSlim writeLock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(writeLock);

        string payload = message.ToJson() + "\n";
        byte[] bytes = Encoding.UTF8.GetBytes(payload);

        await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            writeLock.Release();
        }
    }

    /// <summary>
    /// Reads the next complete newline-delimited UTF-8 <see cref="NetworkMessage"/> from the
    /// <see cref="NetworkStream"/>. Returns <c>null</c> when the remote endpoint closes the connection.
    /// </summary>
    public static async Task<NetworkMessage?> ReceiveMessageAsync(
        NetworkStream stream,
        StringBuilder receiveBuffer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(receiveBuffer);

        byte[] buffer = new byte[BufferSize];

        while (true)
        {
            string? completeLine = TryExtractLine(receiveBuffer);
            if (completeLine != null)
            {
                if (string.IsNullOrWhiteSpace(completeLine))
                    continue;

                return NetworkMessage.FromJson(completeLine);
            }

            int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
            if (bytesRead == 0)
            {
                // Remote endpoint closed the TCP connection gracefully.
                return null;
            }

            string chunk = Encoding.UTF8.GetString(buffer, 0, bytesRead);
            receiveBuffer.Append(chunk);
        }
    }

    private static string? TryExtractLine(StringBuilder buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] == '\n')
            {
                string line = buffer.ToString(0, i).TrimEnd('\r');
                buffer.Remove(0, i + 1);
                return line;
            }
        }

        return null;
    }
}
