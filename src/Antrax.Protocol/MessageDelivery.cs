namespace Antrax.Protocol;

/// <summary>
/// Reliability class for one outbound game call.
/// The TCP adapter sends every class reliably. The UDP adapter honors the class.
/// </summary>
public enum MessageDelivery
{
    Reliable,
    Unreliable,
    UnreliableOrdered,
}

public static class GameDelivery
{
    public static MessageDelivery ForOutbound(string type)
    {
        return type is MessageTypes.Move or MessageTypes.Aim
            ? MessageDelivery.UnreliableOrdered
            : MessageDelivery.Reliable;
    }

    public static MessageDelivery ForSnapshotPush()
    {
        return MessageDelivery.UnreliableOrdered;
    }
}
