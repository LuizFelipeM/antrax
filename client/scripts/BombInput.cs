using Antrax.Protocol;

namespace Antrax.Client;

/// <summary>
/// Turns the bomb_use and bomb_throw input actions into bomb intent.
/// One press of bomb_use starts at most one plant or defuse, and releasing it ends that hold.
/// </summary>
internal sealed class BombInput
{
    public const string UseAction = "bomb_use";
    public const string ThrowAction = "bomb_throw";

    private bool _wasHeld;
    private string? _holding;

    public List<ProtocolMessage> Next(bool useHeld, bool throwPressed, string? phase, string? side, int playerId, ProtocolMessage? bomb)
    {
        var messages = new List<ProtocolMessage>();
        var live = phase == MatchPhases.RoundLive;
        if (!useHeld && _holding is not null)
        {
            if (live)
            {
                messages.Add(new ProtocolMessage { Type = _holding, Held = false });
            }

            _holding = null;
        }

        if (live && throwPressed && bomb?.CarrierId == playerId)
        {
            messages.Add(new ProtocolMessage { Type = MessageTypes.BombThrow });
        }

        if (useHeld && !_wasHeld && live)
        {
            var type = side switch
            {
                LobbySides.Conquer when bomb?.CarrierId == playerId => MessageTypes.BombPlant,
                LobbySides.Protect when bomb?.BombState == BombStates.Planted => MessageTypes.BombDefuse,
                _ => null,
            };
            if (type is not null)
            {
                _holding = type;
                messages.Add(new ProtocolMessage { Type = type, Held = true });
            }
        }

        _wasHeld = useHeld;
        return messages;
    }
}
