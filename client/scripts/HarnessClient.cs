using System.Threading.Tasks;
using Antrax.Protocol;
using Godot;

public partial class HarnessClient : Node
{
    public override async void _Ready()
    {
        var exitCode = 1;
        try
        {
            await RunRoundTripAsync();
            GD.Print("HARNESS_OK");
            exitCode = 0;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"HARNESS_FAIL: {ex.Message}");
            exitCode = 1;
        }

        GetTree().Quit(exitCode);
    }

    private static async Task RunRoundTripAsync()
    {
        var host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        GD.Print($"CLIENT_CONNECT host={host} port={port}");
        using var channel = await LineChannel.ConnectAsync(host, port, timeout.Token);

        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Join,
                Name = ProtocolDefaults.HarnessClientName,
            },
            timeout.Token);

        var joinAck = await channel.ReceiveAsync(timeout.Token);
        if (joinAck.Type != MessageTypes.JoinAck || joinAck.Ok != true || joinAck.PlayerId is null)
        {
            throw new InvalidOperationException($"Expected join_ack, got type={joinAck.Type} ok={joinAck.Ok} error={joinAck.Error}");
        }

        GD.Print($"CLIENT_JOIN_ACK playerId={joinAck.PlayerId}");

        const string pingId = "harness-1";
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Ping,
                Id = pingId,
            },
            timeout.Token);

        var pong = await channel.ReceiveAsync(timeout.Token);
        if (pong.Type != MessageTypes.Pong || pong.Id != pingId)
        {
            throw new InvalidOperationException($"Expected pong id={pingId}, got type={pong.Type} id={pong.Id} error={pong.Error}");
        }

        GD.Print($"CLIENT_PONG id={pong.Id} playerId={pong.PlayerId}");
    }

    private static int ReadPort()
    {
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ProtocolDefaults.Port;
        }

        if (!int.TryParse(raw, out var port) || port is < 1 or > 65535)
        {
            throw new InvalidOperationException($"Invalid ANTRAX_PORT: {raw}");
        }

        return port;
    }
}
