namespace Antrax.Client;

/// <summary>
/// Godot-like transfer modes for one Antrax RPC.
/// These values match the UDP RPC spec bytes. They are not Godot MultiplayerPeer modes.
/// </summary>
public enum AntraxRpcDelivery : byte
{
    Reliable = 1,
    Unreliable = 2,
    UnreliableOrdered = 3,
}
