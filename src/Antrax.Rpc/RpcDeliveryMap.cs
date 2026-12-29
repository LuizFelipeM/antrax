using Antrax.Protocol;

namespace Antrax.Rpc;

public static class RpcDeliveryMap
{
    public static RpcDelivery FromMessage(MessageDelivery delivery)
    {
        return delivery switch
        {
            MessageDelivery.Unreliable => RpcDelivery.Unreliable,
            MessageDelivery.UnreliableOrdered => RpcDelivery.UnreliableOrdered,
            _ => RpcDelivery.Reliable,
        };
    }

    public static MessageDelivery ToMessage(RpcDelivery delivery)
    {
        return delivery switch
        {
            RpcDelivery.Unreliable => MessageDelivery.Unreliable,
            RpcDelivery.UnreliableOrdered => MessageDelivery.UnreliableOrdered,
            _ => MessageDelivery.Reliable,
        };
    }

    public static (RpcDelivery Delivery, RpcChannel Channel) ForMethod(RpcMethodId method, bool push)
    {
        return method switch
        {
            RpcMethodId.Move or RpcMethodId.Aim => (RpcDelivery.UnreliableOrdered, RpcChannel.Intent),
            RpcMethodId.ArenaState or RpcMethodId.BombState when push => (RpcDelivery.UnreliableOrdered, RpcChannel.Snapshot),
            _ => (RpcDelivery.Reliable, RpcChannel.Control),
        };
    }
}
