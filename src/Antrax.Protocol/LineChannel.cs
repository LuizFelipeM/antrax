using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Antrax.Protocol;

public sealed class LineChannel : IMessageChannel
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly TcpClient _client;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _send = new(1, 1);
    private bool _disposed;

    public LineChannel(TcpClient client)
    {
        _client = client;
        RemoteEndPoint = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        var stream = client.GetStream();
        _reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 1024, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n",
        };
    }

    public string RemoteEndPoint { get; }

    public static async Task<LineChannel> ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            client.NoDelay = true;
            return new LineChannel(client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        return SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken);
    }

    public async Task SendAsync(ProtocolMessage message, MessageDelivery delivery, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ = delivery;
        var json = JsonSerializer.Serialize(message, JsonOptions);
        await _send.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await _writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _send.Release();
        }
    }

    public async Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var line = await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (line is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        var message = JsonSerializer.Deserialize<ProtocolMessage>(line, JsonOptions);
        if (message is null || string.IsNullOrWhiteSpace(message.Type))
        {
            throw new InvalidDataException($"Invalid protocol message: {line}");
        }

        return message;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _send.Dispose();
        _writer.Dispose();
        _reader.Dispose();
        _client.Dispose();
    }
}
