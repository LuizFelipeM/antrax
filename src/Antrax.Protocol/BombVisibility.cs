namespace Antrax.Protocol;

/// <summary>
/// Client-side bomb visibility. The server still reports the full bomb
/// snapshot to every player. Pickup, throw, plant, and defuse stay on the server.
/// </summary>
public static class BombVisibility
{
    /// <summary>
    /// Conquer always sees a live bomb. Protect does not see a carried bomb,
    /// and sees the bomb when it is on the floor, thrown, or planted.
    /// </summary>
    public static bool SeesBomb(string? viewerSide, ProtocolMessage? bomb)
    {
        if (bomb is null || bomb.BombState is null or BombStates.None || bomb.X is null || bomb.Y is null)
        {
            return false;
        }

        return viewerSide != LobbySides.Protect || bomb.BombState != BombStates.Carried;
    }

    /// <summary>
    /// The blank bomb arrow is removed. No side draws it.
    /// </summary>
    public static bool DrawsBombArrow(string? viewerSide)
    {
        _ = viewerSide;
        return false;
    }
}
