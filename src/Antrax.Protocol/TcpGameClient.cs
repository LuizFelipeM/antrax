using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Antrax.Protocol;

/// <summary>
/// TCP JSON adapter for <see cref="IGameClient"/>. Framing, NoDelay, and the
/// optional request wait stay inside this adapter.
/// </summary>
public sealed class TcpGameClient : IGameClient
{
    private readonly ConcurrentQueue<ProtocolMessage> _errors = new();
    private Channel<ProtocolMessage> _replies = Channel.CreateUnbounded<ProtocolMessage>();
    private readonly object _requestGate = new();
    private IMessageChannel? _channel;
    private CancellationTokenSource? _pumpCts;
    private Task? _pump;
    private TaskCompletionSource<ProtocolMessage>? _pending;
    private string[] _pendingTypes = [];
    private Exception? _fault;
    private bool _disposed;
    private int _playerId;

    public string RemoteEndPoint => _channel?.RemoteEndPoint ?? "";

    public int PlayerId => _playerId;

    public bool IsConnected => _channel is not null && _fault is null && !_disposed;

    public SnapshotBuffer Snapshots { get; } = new();

    /// <summary>
    /// When true, unmatched replies are kept for <see cref="ReceiveAsync"/>.
    /// The windowed client leaves this off and reads snapshots from the buffer.
    /// </summary>
    public bool QueueReplies { get; set; } = true;

    public static async Task<IGameClient> OpenAsync(string host, int port, CancellationToken cancellationToken)
    {
        var client = new TcpGameClient();
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CloseChannel();
        _replies = Channel.CreateUnbounded<ProtocolMessage>();
        _fault = null;
        _channel = await TcpMessageTransport.ConnectAsync(host, port, cancellationToken, includePushedSnapshots: true)
            .ConfigureAwait(false);
        _pumpCts = new CancellationTokenSource();
        _pump = Task.Run(() => PumpAsync(_pumpCts.Token), CancellationToken.None);
    }

    public async Task<JoinResult> JoinAsync(string name, string? joinCode, CancellationToken cancellationToken)
    {
        try
        {
            var join = new ProtocolMessage { Type = MessageTypes.Join, Name = name };
            if (!string.IsNullOrWhiteSpace(joinCode))
            {
                join.JoinCode = joinCode;
            }

            var reply = await RequestAsync(join, cancellationToken).ConfigureAwait(false);
            if (reply.Type == MessageTypes.Error)
            {
                return JoinResult.Refused(reply.Error);
            }

            if (reply.Type != MessageTypes.JoinAck || reply.Ok != true || reply.PlayerId is null)
            {
                return JoinResult.Refused(reply.Error ?? reply.Type);
            }

            _playerId = reply.PlayerId.Value;
            return JoinResult.Accepted(_playerId);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            return JoinResult.Lost();
        }
    }

    public async Task<ProtocolMessage> RequestAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        if (_channel is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        var waiter = new TaskCompletionSource<ProtocolMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_requestGate)
        {
            if (_pending is not null)
            {
                throw new InvalidOperationException("A request is already waiting for a reply.");
            }

            _pending = waiter;
            _pendingTypes = ExpectedReplies(message.Type);
        }

        try
        {
            await _channel.SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken)
                .ConfigureAwait(false);
            using var registration = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
            return await waiter.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_requestGate)
            {
                if (ReferenceEquals(_pending, waiter))
                {
                    _pending = null;
                    _pendingTypes = [];
                }
            }
        }
    }

    public async Task SendIntentAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        if (_channel is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        await _channel.SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken)
            .ConfigureAwait(false);
    }

    public Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        return SendIntentAsync(message, cancellationToken);
    }

    public async Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        try
        {
            return await _replies.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException ex)
        {
            throw new IOException("Connection closed before a protocol message arrived.", ex);
        }
    }

    public bool TryDequeueError(out ProtocolMessage refusal)
    {
        return _errors.TryDequeue(out refusal!);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseChannel();
    }

    private async Task PumpAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && _channel is not null)
            {
                var message = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                Dispatch(message);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _fault = ex;
            FailPending(ex);
        }
    }

    private void Dispatch(ProtocolMessage message)
    {
        if (message.Type is MessageTypes.Arena or MessageTypes.Combat or MessageTypes.Bomb)
        {
            Snapshots.Ingest(message, DateTime.UtcNow);
        }

        TaskCompletionSource<ProtocolMessage>? waiter = null;
        lock (_requestGate)
        {
            if (_pending is not null && MatchesPending(message))
            {
                waiter = _pending;
                _pending = null;
                _pendingTypes = [];
            }
        }

        if (waiter is not null)
        {
            waiter.TrySetResult(message);
            return;
        }

        if (MessageTypes.IsPushedSnapshot(message))
        {
            return;
        }

        if (QueueReplies)
        {
            _replies.Writer.TryWrite(message);
        }

        if (message.Type == MessageTypes.Error)
        {
            _errors.Enqueue(message);
        }
    }

    private bool MatchesPending(ProtocolMessage message)
    {
        if (MessageTypes.IsPushedSnapshot(message))
        {
            return false;
        }

        if (message.Type == MessageTypes.Error)
        {
            return true;
        }

        return _pendingTypes.Contains(message.Type);
    }

    private void FailPending(Exception error)
    {
        TaskCompletionSource<ProtocolMessage>? waiter;
        lock (_requestGate)
        {
            waiter = _pending;
            _pending = null;
            _pendingTypes = [];
        }

        waiter?.TrySetException(error);
    }

    private void ThrowIfFaulted()
    {
        if (_fault is not null)
        {
            throw new IOException("Connection closed before a protocol message arrived.", _fault);
        }
    }

    private void CloseChannel()
    {
        try
        {
            _pumpCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _channel?.Dispose();
        _channel = null;
        _replies.Writer.TryComplete();
        try
        {
            _pump?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _pumpCts?.Dispose();
        _pumpCts = null;
        _pump = null;
        FailPending(new IOException("Connection closed before a protocol message arrived."));
        Snapshots.Clear();
        _playerId = 0;
    }

    internal static string[] ExpectedReplies(string requestType)
    {
        return requestType switch
        {
            MessageTypes.Join => [MessageTypes.JoinAck],
            MessageTypes.Ping => [MessageTypes.Pong],
            MessageTypes.Session => [MessageTypes.SessionState],
            MessageTypes.Ready or MessageTypes.Unready or MessageTypes.Lobby => [MessageTypes.LobbyState],
            MessageTypes.Phase => [MessageTypes.Phase],
            MessageTypes.Timer => [MessageTypes.Timer],
            MessageTypes.Sides => [MessageTypes.Sides],
            MessageTypes.Score => [MessageTypes.Score],
            MessageTypes.Move or MessageTypes.Aim or MessageTypes.Arena => [MessageTypes.Arena],
            MessageTypes.Character or MessageTypes.Attack or MessageTypes.Skill or MessageTypes.Combat => [MessageTypes.Combat],
            MessageTypes.Bomb or MessageTypes.BombThrow or MessageTypes.BombPlant or MessageTypes.BombDefuse => [MessageTypes.Bomb],
            _ => [],
        };
    }
}
