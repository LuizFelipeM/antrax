namespace Antrax.Protocol;

/// <summary>
/// Reliability class for one outbound game call.
/// The TCP adapter sends every class reliably for now. A later UDP adapter
/// can honor the class without changing callers.
/// </summary>
public enum MessageDelivery
{
    Reliable,
    Unreliable,
}

public static class GameDelivery
{
    public static MessageDelivery ForOutbound(string type)
    {
        return type is MessageTypes.Move or MessageTypes.Aim
            ? MessageDelivery.Unreliable
            : MessageDelivery.Reliable;
    }

    public static MessageDelivery ForSnapshotPush()
    {
        return MessageDelivery.Unreliable;
    }
}
