namespace Antrax.Client;

/// <summary>
/// One inbound Antrax RPC. Payload bytes stay opaque. This facade does not decode them.
/// </summary>
public readonly record struct AntraxRpcCall(
    int SenderPeerId,
    string Method,
    AntraxRpcDelivery Delivery,
    ReadOnlyMemory<byte> Payload);
