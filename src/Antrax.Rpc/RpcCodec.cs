using Antrax.Protocol;

namespace Antrax.Rpc;

public readonly struct RpcFrame
{
    public RpcPacketKind Kind { get; init; }

    public ushort Version { get; init; }

    public ReadOnlyMemory<byte> Body { get; init; }
}

public readonly struct RpcCallFrame
{
    public RpcDelivery Delivery { get; init; }

    public RpcChannel Channel { get; init; }

    public RpcMethodId Method { get; init; }

    public uint Sequence { get; init; }

    public ReadOnlyMemory<byte> Payload { get; init; }
}

public static class RpcCodec
{
    public static byte[] EncodePrefix(RpcPacketKind kind, ReadOnlySpan<byte> body)
    {
        if (RpcProtocol.PrefixSize + body.Length > RpcProtocol.MaxFrameSize)
        {
            throw new InvalidDataException("frame exceeds the packet bound");
        }

        var frame = new byte[RpcProtocol.PrefixSize + body.Length];
        var writer = new ByteWriter(frame);
        writer.WritePrefix(kind);
        writer.WriteBytes(body);
        return frame;
    }

    public static bool TryReadPrefix(ReadOnlySpan<byte> frame, out RpcPacketKind kind, out ushort version, out ReadOnlySpan<byte> body)
    {
        kind = 0;
        version = 0;
        body = default;
        if (frame.Length < RpcProtocol.PrefixSize || frame.Length > RpcProtocol.MaxFrameSize)
        {
            return false;
        }

        if (!frame[..4].SequenceEqual(RpcProtocol.Magic) || frame[7] != 0)
        {
            return false;
        }

        version = BinaryPrimitivesVersion(frame);
        kind = (RpcPacketKind)frame[6];
        body = frame[RpcProtocol.PrefixSize..];
        return Enum.IsDefined(kind);
    }

    public static byte[] EncodeRpc(RpcDelivery delivery, RpcChannel channel, RpcMethodId method, uint sequence, ReadOnlySpan<byte> payload)
    {
        if (sequence == 0)
        {
            throw new InvalidDataException("sequence 0 is malformed");
        }

        Span<byte> header = stackalloc byte[10 + payload.Length];
        var writer = new ByteWriter(header);
        writer.WriteByte((byte)delivery);
        writer.WriteByte((byte)channel);
        writer.WriteUInt16((ushort)method);
        writer.WriteUInt32(sequence);
        writer.WriteUInt16((ushort)payload.Length);
        writer.WriteBytes(payload);
        return EncodePrefix(RpcPacketKind.Rpc, header[..writer.Length]);
    }

    public static RpcCallFrame DecodeRpc(ReadOnlySpan<byte> body)
    {
        var reader = new ByteReader(body);
        var delivery = (RpcDelivery)reader.ReadByte();
        var channel = (RpcChannel)reader.ReadByte();
        var method = (RpcMethodId)reader.ReadUInt16();
        var sequence = reader.ReadUInt32();
        var length = reader.ReadUInt16();
        if (sequence == 0 || reader.Remaining != length)
        {
            throw new InvalidDataException("rpc frame is malformed");
        }

        if (!Enum.IsDefined(delivery) || !Enum.IsDefined(channel) || !RpcMethods.IsKnown(method))
        {
            throw new InvalidDataException("rpc frame is malformed");
        }

        var payload = reader.ReadBytes(length).ToArray();
        return new RpcCallFrame
        {
            Delivery = delivery,
            Channel = channel,
            Method = method,
            Sequence = sequence,
            Payload = payload,
        };
    }

    public static byte[] EncodePayload(ProtocolMessage message, out RpcMethodId method, out bool push)
    {
        push = message.Push == true;
        method = RpcMethods.FromMessage(message, push);
        Span<byte> buffer = stackalloc byte[RpcProtocol.MaxFrameSize];
        var writer = new ByteWriter(buffer);
        WritePayload(ref writer, method, message, push);
        return buffer[..writer.Length].ToArray();
    }

    public static ProtocolMessage DecodePayload(RpcMethodId method, ReadOnlySpan<byte> payload)
    {
        var reader = new ByteReader(payload);
        var message = ReadPayload(ref reader, method);
        reader.ExpectEnd();
        return message;
    }

    public static RpcMethodId MethodForRequest(string type)
    {
        return type switch
        {
            MessageTypes.Join => RpcMethodId.Join,
            MessageTypes.Ping => RpcMethodId.Ping,
            MessageTypes.Session => RpcMethodId.Session,
            MessageTypes.Ready => RpcMethodId.Ready,
            MessageTypes.Unready => RpcMethodId.Unready,
            MessageTypes.Lobby => RpcMethodId.Lobby,
            MessageTypes.Phase => RpcMethodId.Phase,
            MessageTypes.Timer => RpcMethodId.Timer,
            MessageTypes.Sides => RpcMethodId.Sides,
            MessageTypes.Score => RpcMethodId.Score,
            MessageTypes.Move => RpcMethodId.Move,
            MessageTypes.Aim => RpcMethodId.Aim,
            MessageTypes.Arena => RpcMethodId.Arena,
            MessageTypes.Character => RpcMethodId.Character,
            MessageTypes.Attack => RpcMethodId.Attack,
            MessageTypes.Skill => RpcMethodId.Skill,
            MessageTypes.Combat => RpcMethodId.Combat,
            MessageTypes.Bomb => RpcMethodId.Bomb,
            MessageTypes.BombThrow => RpcMethodId.BombThrow,
            MessageTypes.BombPlant => RpcMethodId.BombPlant,
            MessageTypes.BombDefuse => RpcMethodId.BombDefuse,
            MessageTypes.CyberCredits => RpcMethodId.CyberCredits,
            MessageTypes.Purchases => RpcMethodId.Purchases,
            MessageTypes.Items => RpcMethodId.Items,
            _ => throw new InvalidDataException($"unknown type '{type}'"),
        };
    }

    private static ushort BinaryPrimitivesVersion(ReadOnlySpan<byte> frame)
    {
        return (ushort)(frame[4] | (frame[5] << 8));
    }

    private static void WritePayload(ref ByteWriter writer, RpcMethodId method, ProtocolMessage message, bool push)
    {
        switch (method)
        {
            case RpcMethodId.Join:
                writer.WriteString((message.Name ?? "").Trim(), RpcProtocol.MaxNameBytes);
                writer.WriteOptionalString(string.IsNullOrWhiteSpace(message.JoinCode) ? null : message.JoinCode.Trim(), RpcProtocol.MaxJoinCodeBytes);
                writer.WriteOptionalString(string.IsNullOrWhiteSpace(message.ReconnectToken) ? null : message.ReconnectToken.Trim(), RpcProtocol.MaxReconnectTokenBytes);
                break;
            case RpcMethodId.Ping:
                writer.WriteString(message.Id ?? "", RpcProtocol.MaxProbeIdBytes);
                break;
            case RpcMethodId.Move:
                writer.WriteByte(PackMove(message));
                break;
            case RpcMethodId.Aim:
                writer.WriteSingle(ToF32(message.AimX));
                writer.WriteSingle(ToF32(message.AimY));
                break;
            case RpcMethodId.Character:
                writer.WriteByte(CharacterByte(message.Character, required: true));
                break;
            case RpcMethodId.Attack:
                var hasAim = message.AimX is not null && message.AimY is not null;
                writer.WriteBool(hasAim);
                if (hasAim)
                {
                    writer.WriteSingle(ToF32(message.AimX));
                    writer.WriteSingle(ToF32(message.AimY));
                }

                break;
            case RpcMethodId.Skill:
                writer.WriteByte(SkillByte(message.Slot));
                var skillAim = message.AimX is not null && message.AimY is not null;
                writer.WriteBool(skillAim);
                if (skillAim)
                {
                    writer.WriteSingle(ToF32(message.AimX));
                    writer.WriteSingle(ToF32(message.AimY));
                }

                writer.WriteBool(message.Held == true);
                break;
            case RpcMethodId.BombPlant:
            case RpcMethodId.BombDefuse:
                writer.WriteBool(message.Held == true);
                break;
            case RpcMethodId.Purchases:
                writer.WriteByte(PurchaseByte(message.Purchase));
                writer.WriteByte(PlaytestNumbers.ItemByte(message.Item));
                writer.WriteBool(message.TargetId is not null);
                if (message.TargetId is not null)
                {
                    writer.WriteInt32(message.TargetId.Value);
                }

                break;
            case RpcMethodId.CyberCreditsState:
            case RpcMethodId.PurchasesState:
            case RpcMethodId.ItemsState:
                WriteStore(ref writer, message, method == RpcMethodId.ItemsState || method == RpcMethodId.PurchasesState);
                break;
            case RpcMethodId.JoinAck:
                writer.WriteInt32(message.PlayerId ?? 0);
                writer.WriteString(message.Name ?? "", RpcProtocol.MaxNameBytes);
                writer.WriteOptionalString(string.IsNullOrWhiteSpace(message.ReconnectToken) ? null : message.ReconnectToken.Trim(), RpcProtocol.MaxReconnectTokenBytes);
                break;
            case RpcMethodId.Pong:
                writer.WriteString(message.Id ?? "", RpcProtocol.MaxProbeIdBytes);
                writer.WriteInt32(message.PlayerId ?? 0);
                break;
            case RpcMethodId.SessionState:
                WriteSessionPlayers(ref writer, message.Players);
                break;
            case RpcMethodId.LobbyState:
                writer.WriteByte(LobbyPhaseByte(message.Phase));
                WriteLobbyPlayers(ref writer, message.Players);
                break;
            case RpcMethodId.PhaseState:
                writer.WriteByte(PhaseByte(message.Phase));
                writer.WriteBool(message.CanFight == true);
                writer.WriteByte((byte)(message.Round ?? 0));
                writer.WriteByte(SideByte(message.Side));
                break;
            case RpcMethodId.TimerState:
                writer.WriteUInt16((ushort)Math.Clamp(message.Timer ?? 0, 0, ushort.MaxValue));
                break;
            case RpcMethodId.SidesState:
                writer.WriteBool(message.Swapped == true);
                WriteLobbyPlayers(ref writer, message.Players);
                break;
            case RpcMethodId.ScoreState:
                writer.WriteByte((byte)Math.Clamp(message.ConquerScore ?? 0, 0, 255));
                writer.WriteByte((byte)Math.Clamp(message.ProtectScore ?? 0, 0, 255));
                break;
            case RpcMethodId.ArenaState:
                WriteArena(ref writer, message, push, combat: false);
                break;
            case RpcMethodId.CombatState:
                WriteArena(ref writer, message, push, combat: true);
                break;
            case RpcMethodId.BombState:
                WriteBomb(ref writer, message, push);
                break;
            case RpcMethodId.Refusal:
                writer.WriteString(message.Error ?? "error", RpcProtocol.MaxRefusalBytes);
                break;
            default:
                break;
        }
    }

    private static ProtocolMessage ReadPayload(ref ByteReader reader, RpcMethodId method)
    {
        var message = new ProtocolMessage { Type = RpcMethods.ToMessageType(method) };
        switch (method)
        {
            case RpcMethodId.Join:
                message.Name = reader.ReadString(RpcProtocol.MaxNameBytes);
                message.JoinCode = reader.ReadOptionalString(RpcProtocol.MaxJoinCodeBytes);
                message.ReconnectToken = reader.ReadOptionalString(RpcProtocol.MaxReconnectTokenBytes);
                break;
            case RpcMethodId.Ping:
                message.Id = reader.ReadString(RpcProtocol.MaxProbeIdBytes);
                break;
            case RpcMethodId.Move:
                UnpackMove(reader.ReadByte(), message);
                break;
            case RpcMethodId.Aim:
                message.AimX = reader.ReadSingle();
                message.AimY = reader.ReadSingle();
                break;
            case RpcMethodId.Character:
                message.Character = CharacterName(reader.ReadByte(), required: true);
                break;
            case RpcMethodId.Attack:
                if (reader.ReadBool())
                {
                    message.AimX = reader.ReadSingle();
                    message.AimY = reader.ReadSingle();
                }

                break;
            case RpcMethodId.Skill:
                message.Slot = SkillName(reader.ReadByte());
                if (reader.ReadBool())
                {
                    message.AimX = reader.ReadSingle();
                    message.AimY = reader.ReadSingle();
                }

                if (reader.ReadBool())
                {
                    message.Held = true;
                }

                break;
            case RpcMethodId.BombPlant:
            case RpcMethodId.BombDefuse:
                message.Held = reader.ReadBool();
                break;
            case RpcMethodId.Purchases:
                message.Purchase = PurchaseName(reader.ReadByte());
                message.Item = PlaytestNumbers.ItemId(reader.ReadByte());
                if (reader.ReadBool())
                {
                    message.TargetId = reader.ReadInt32();
                }

                break;
            case RpcMethodId.CyberCreditsState:
            case RpcMethodId.PurchasesState:
            case RpcMethodId.ItemsState:
                ReadStore(ref reader, message, method is RpcMethodId.ItemsState or RpcMethodId.PurchasesState);
                break;
            case RpcMethodId.JoinAck:
                message.Ok = true;
                message.PlayerId = reader.ReadInt32();
                message.Name = reader.ReadString(RpcProtocol.MaxNameBytes);
                message.ReconnectToken = reader.ReadOptionalString(RpcProtocol.MaxReconnectTokenBytes);
                break;
            case RpcMethodId.Pong:
                message.Id = reader.ReadString(RpcProtocol.MaxProbeIdBytes);
                message.PlayerId = reader.ReadInt32();
                break;
            case RpcMethodId.SessionState:
                message.Players = ReadSessionPlayers(ref reader);
                break;
            case RpcMethodId.LobbyState:
                message.Phase = LobbyPhaseName(reader.ReadByte());
                message.Players = ReadLobbyPlayers(ref reader);
                break;
            case RpcMethodId.PhaseState:
                message.Phase = PhaseName(reader.ReadByte());
                message.CanFight = reader.ReadBool();
                message.Round = reader.ReadByte();
                message.Side = SideName(reader.ReadByte());
                break;
            case RpcMethodId.TimerState:
                message.Timer = reader.ReadUInt16();
                break;
            case RpcMethodId.SidesState:
                message.Swapped = reader.ReadBool();
                message.Players = ReadLobbyPlayers(ref reader);
                break;
            case RpcMethodId.ScoreState:
                message.ConquerScore = reader.ReadByte();
                message.ProtectScore = reader.ReadByte();
                break;
            case RpcMethodId.ArenaState:
                ReadArena(ref reader, message, combat: false);
                break;
            case RpcMethodId.CombatState:
                ReadArena(ref reader, message, combat: true);
                break;
            case RpcMethodId.BombState:
                ReadBomb(ref reader, message);
                break;
            case RpcMethodId.Refusal:
                message.Error = reader.ReadString(RpcProtocol.MaxRefusalBytes);
                break;
        }

        return message;
    }

    private static byte PackMove(ProtocolMessage message)
    {
        byte bits = 0;
        if (message.W == true)
        {
            bits |= 1;
        }

        if (message.A == true)
        {
            bits |= 2;
        }

        if (message.S == true)
        {
            bits |= 4;
        }

        if (message.D == true)
        {
            bits |= 8;
        }

        return bits;
    }

    private static void UnpackMove(byte bits, ProtocolMessage message)
    {
        if ((bits & 0xF0) != 0)
        {
            throw new InvalidDataException("move bits are malformed");
        }

        message.W = (bits & 1) != 0;
        message.A = (bits & 2) != 0;
        message.S = (bits & 4) != 0;
        message.D = (bits & 8) != 0;
    }

    private static void WriteSessionPlayers(ref ByteWriter writer, List<SessionPlayer>? players)
    {
        var list = players ?? [];
        if (list.Count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        writer.WriteByte((byte)list.Count);
        foreach (var player in list)
        {
            writer.WriteInt32(player.PlayerId);
            writer.WriteString(player.Name ?? "", RpcProtocol.MaxNameBytes);
        }
    }

    private static List<SessionPlayer> ReadSessionPlayers(ref ByteReader reader)
    {
        var count = reader.ReadByte();
        if (count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        var players = new List<SessionPlayer>(count);
        for (var i = 0; i < count; i++)
        {
            players.Add(new SessionPlayer
            {
                PlayerId = reader.ReadInt32(),
                Name = reader.ReadString(RpcProtocol.MaxNameBytes),
            });
        }

        return players;
    }

    private static void WriteLobbyPlayers(ref ByteWriter writer, List<SessionPlayer>? players)
    {
        var list = players ?? [];
        if (list.Count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        writer.WriteByte((byte)list.Count);
        foreach (var player in list)
        {
            writer.WriteInt32(player.PlayerId);
            writer.WriteString(player.Name ?? "", RpcProtocol.MaxNameBytes);
            writer.WriteBool(player.Ready == true);
            writer.WriteByte(SideByte(player.Side));
            writer.WriteBool(player.CanPlay is not null);
            if (player.CanPlay is not null)
            {
                writer.WriteBool(player.CanPlay.Value);
            }
        }
    }

    private static List<SessionPlayer> ReadLobbyPlayers(ref ByteReader reader)
    {
        var count = reader.ReadByte();
        if (count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        var players = new List<SessionPlayer>(count);
        for (var i = 0; i < count; i++)
        {
            var player = new SessionPlayer
            {
                PlayerId = reader.ReadInt32(),
                Name = reader.ReadString(RpcProtocol.MaxNameBytes),
                Ready = reader.ReadBool(),
                Side = SideName(reader.ReadByte()),
            };
            if (reader.ReadBool())
            {
                player.CanPlay = reader.ReadBool();
            }

            players.Add(player);
        }

        return players;
    }

    private static void WriteArena(ref ByteWriter writer, ProtocolMessage message, bool push, bool combat)
    {
        writer.WriteBool(push);
        writer.WriteUInt32((uint)(message.Tick ?? 0));
        writer.WriteByte(PhaseByte(message.Phase));
        writer.WriteBool(message.CanFight == true);
        var players = message.Players ?? [];
        if (players.Count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        writer.WriteByte((byte)players.Count);
        foreach (var player in players)
        {
            WriteArenaPlayer(ref writer, player);
        }

        var projectiles = message.Projectiles ?? [];
        if (projectiles.Count > RpcProtocol.MaxProjectiles)
        {
            throw new InvalidDataException("projectile count is malformed");
        }

        writer.WriteByte((byte)projectiles.Count);
        foreach (var projectile in projectiles)
        {
            writer.WriteInt32(projectile.ProjectileId);
            writer.WriteInt32(projectile.OwnerId);
            writer.WriteByte(CharacterByte(projectile.Character, required: false));
            writer.WriteSingle((float)projectile.X);
            writer.WriteSingle((float)projectile.Y);
        }

        if (combat)
        {
            writer.WriteByte(SideByte(message.Side));
            writer.WriteByte(CauseByte(message.RoundEndCause));
        }
    }

    private static void ReadArena(ref ByteReader reader, ProtocolMessage message, bool combat)
    {
        message.Push = reader.ReadBool() ? true : null;
        message.Tick = (int)reader.ReadUInt32();
        message.Phase = PhaseName(reader.ReadByte());
        message.CanFight = reader.ReadBool();
        var playerCount = reader.ReadByte();
        if (playerCount > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        var players = new List<SessionPlayer>(playerCount);
        for (var i = 0; i < playerCount; i++)
        {
            players.Add(ReadArenaPlayer(ref reader));
        }

        message.Players = players;
        var projectileCount = reader.ReadByte();
        if (projectileCount > RpcProtocol.MaxProjectiles)
        {
            throw new InvalidDataException("projectile count is malformed");
        }

        var projectiles = new List<ProjectileState>(projectileCount);
        for (var i = 0; i < projectileCount; i++)
        {
            projectiles.Add(new ProjectileState
            {
                ProjectileId = reader.ReadInt32(),
                OwnerId = reader.ReadInt32(),
                Character = CharacterName(reader.ReadByte(), required: false),
                X = reader.ReadSingle(),
                Y = reader.ReadSingle(),
            });
        }

        message.Projectiles = projectiles;
        if (combat)
        {
            message.Side = SideName(reader.ReadByte());
            message.RoundEndCause = CauseName(reader.ReadByte());
        }
    }

    private static void WriteArenaPlayer(ref ByteWriter writer, SessionPlayer player)
    {
        writer.WriteInt32(player.PlayerId);
        writer.WriteString(player.Name ?? "", RpcProtocol.MaxNameBytes);
        writer.WriteByte(SideByte(player.Side));
        var onMap = player.OnMap == true;
        writer.WriteBool(onMap);
        writer.WriteByte(CharacterByte(player.Character, required: false));
        if (onMap)
        {
            writer.WriteSingle(ToF32(player.X));
            writer.WriteSingle(ToF32(player.Y));
            writer.WriteSingle(ToF32(player.AimX));
            writer.WriteSingle(ToF32(player.AimY));
        }

        WriteOptionalUInt16(ref writer, player.Health);
        WriteOptionalUInt16(ref writer, player.MaxHealth);
        writer.WriteBool(player.Alive is not null);
        if (player.Alive is not null)
        {
            writer.WriteBool(player.Alive.Value);
        }

        writer.WriteBool(player.Cooldown is not null);
        if (player.Cooldown is not null)
        {
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(player.Cooldown.Value * 1000), 0, ushort.MaxValue));
        }

        WriteOptionalUInt16(ref writer, player.AttackCount);
        var skills = player.SkillRmb is not null;
        writer.WriteBool(skills);
        if (skills)
        {
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(player.SkillRmb!.Value * 1000), 0, ushort.MaxValue));
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round((player.SkillQ ?? 0) * 1000), 0, ushort.MaxValue));
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round((player.SkillE ?? 0) * 1000), 0, ushort.MaxValue));
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round((player.SkillSpace ?? 0) * 1000), 0, ushort.MaxValue));
            writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round((player.SkillF ?? 0) * 1000), 0, ushort.MaxValue));
        }

        WriteOptionalUInt16(ref writer, player.Charges);
        WriteOptionalUInt16(ref writer, player.Shield);
    }

    private static SessionPlayer ReadArenaPlayer(ref ByteReader reader)
    {
        var player = new SessionPlayer
        {
            PlayerId = reader.ReadInt32(),
            Name = reader.ReadString(RpcProtocol.MaxNameBytes),
            Side = SideName(reader.ReadByte()),
            OnMap = reader.ReadBool(),
            Character = CharacterName(reader.ReadByte(), required: false),
        };
        if (player.OnMap == true)
        {
            player.X = reader.ReadSingle();
            player.Y = reader.ReadSingle();
            player.AimX = reader.ReadSingle();
            player.AimY = reader.ReadSingle();
        }

        player.Health = ReadOptionalUInt16(ref reader);
        player.MaxHealth = ReadOptionalUInt16(ref reader);
        if (reader.ReadBool())
        {
            player.Alive = reader.ReadBool();
        }

        if (reader.ReadBool())
        {
            player.Cooldown = reader.ReadUInt16() / 1000.0;
        }

        player.AttackCount = ReadOptionalUInt16(ref reader);
        if (reader.ReadBool())
        {
            player.SkillRmb = reader.ReadUInt16() / 1000.0;
            player.SkillQ = reader.ReadUInt16() / 1000.0;
            player.SkillE = reader.ReadUInt16() / 1000.0;
            player.SkillSpace = reader.ReadUInt16() / 1000.0;
            player.SkillF = reader.ReadUInt16() / 1000.0;
        }

        player.Charges = ReadOptionalUInt16(ref reader);
        player.Shield = ReadOptionalUInt16(ref reader);
        return player;
    }

    private static void WriteBomb(ref ByteWriter writer, ProtocolMessage message, bool push)
    {
        writer.WriteBool(push);
        writer.WriteUInt32((uint)(message.Tick ?? 0));
        writer.WriteByte(PhaseByte(message.Phase));
        writer.WriteByte(BombStateByte(message.BombState));
        writer.WriteByte(BombActionByte(message.BombAction));
        writer.WriteByte(SideByte(message.Side));
        writer.WriteByte(CauseByte(message.RoundEndCause));
        var body = message.BombState is not null && message.BombState != BombStates.None;
        writer.WriteBool(body);
        if (body)
        {
            writer.WriteSingle(ToF32(message.X));
            writer.WriteSingle(ToF32(message.Y));
            writer.WriteInt32(message.CarrierId ?? 0);
            writer.WriteByte(SiteByte(message.SiteId));
        }

        writer.WriteBool(message.ActorId is not null);
        if (message.ActorId is not null)
        {
            writer.WriteInt32(message.ActorId.Value);
            writer.WriteUInt16((ushort)Math.Clamp(message.ProgressMs ?? 0, 0, ushort.MaxValue));
        }

        writer.WriteBool(message.SecureMs is not null);
        if (message.SecureMs is not null)
        {
            writer.WriteUInt16((ushort)Math.Clamp(message.SecureMs.Value, 0, ushort.MaxValue));
        }
    }

    private static void ReadBomb(ref ByteReader reader, ProtocolMessage message)
    {
        message.Push = reader.ReadBool() ? true : null;
        message.Tick = (int)reader.ReadUInt32();
        message.Phase = PhaseName(reader.ReadByte());
        message.BombState = BombStateName(reader.ReadByte());
        message.BombAction = BombActionName(reader.ReadByte());
        message.Side = SideName(reader.ReadByte());
        message.RoundEndCause = CauseName(reader.ReadByte());
        if (reader.ReadBool())
        {
            message.X = reader.ReadSingle();
            message.Y = reader.ReadSingle();
            var carrier = reader.ReadInt32();
            message.CarrierId = carrier == 0 ? null : carrier;
            message.SiteId = SiteName(reader.ReadByte());
        }

        if (reader.ReadBool())
        {
            message.ActorId = reader.ReadInt32();
            message.ProgressMs = reader.ReadUInt16();
        }

        if (reader.ReadBool())
        {
            message.SecureMs = reader.ReadUInt16();
        }
    }

    private static void WriteOptionalUInt16(ref ByteWriter writer, int? value)
    {
        writer.WriteBool(value is not null);
        if (value is not null)
        {
            writer.WriteUInt16((ushort)Math.Clamp(value.Value, 0, ushort.MaxValue));
        }
    }

    private static int? ReadOptionalUInt16(ref ByteReader reader)
    {
        return reader.ReadBool() ? reader.ReadUInt16() : null;
    }

    private static float ToF32(double? value) => (float)(value ?? 0);

    private static byte PhaseByte(string? phase) => phase switch
    {
        MatchPhases.Lobby => 1,
        MatchPhases.MatchStart => 2,
        MatchPhases.RoundLive => 3,
        MatchPhases.RoundEnd => 4,
        MatchPhases.Intermission => 5,
        MatchPhases.MatchEnd => 6,
        MatchPhases.ReturnToLobby => 7,
        _ => throw new InvalidDataException("phase is malformed"),
    };

    private static string PhaseName(byte value) => value switch
    {
        1 => MatchPhases.Lobby,
        2 => MatchPhases.MatchStart,
        3 => MatchPhases.RoundLive,
        4 => MatchPhases.RoundEnd,
        5 => MatchPhases.Intermission,
        6 => MatchPhases.MatchEnd,
        7 => MatchPhases.ReturnToLobby,
        _ => throw new InvalidDataException("phase is malformed"),
    };

    private static byte LobbyPhaseByte(string? phase) => phase switch
    {
        LobbyPhases.Lobby => 1,
        LobbyPhases.Started => 2,
        _ => throw new InvalidDataException("lobby phase is malformed"),
    };

    private static string LobbyPhaseName(byte value) => value switch
    {
        1 => LobbyPhases.Lobby,
        2 => LobbyPhases.Started,
        _ => throw new InvalidDataException("lobby phase is malformed"),
    };

    private static byte SideByte(string? side) => side switch
    {
        null or "" => 0,
        LobbySides.Conquer => 1,
        LobbySides.Protect => 2,
        _ => throw new InvalidDataException("side is malformed"),
    };

    private static string? SideName(byte value) => value switch
    {
        0 => null,
        1 => LobbySides.Conquer,
        2 => LobbySides.Protect,
        _ => throw new InvalidDataException("side is malformed"),
    };

    private static byte CharacterByte(string? character, bool required) => character switch
    {
        null or "" when !required => 0,
        "brakk" => 1,
        "vexa" => 2,
        "oryn" => 3,
        _ => throw new InvalidDataException("character is malformed"),
    };

    private static string? CharacterName(byte value, bool required) => value switch
    {
        0 when !required => null,
        1 => "brakk",
        2 => "vexa",
        3 => "oryn",
        _ => throw new InvalidDataException("character is malformed"),
    };

    private static byte SkillByte(string? slot) => slot switch
    {
        "rmb" => 1,
        "q" => 2,
        "e" => 3,
        "space" => 4,
        "f" => 5,
        _ => throw new InvalidDataException("skill slot is malformed"),
    };

    private static string SkillName(byte value) => value switch
    {
        1 => "rmb",
        2 => "q",
        3 => "e",
        4 => "space",
        5 => "f",
        _ => throw new InvalidDataException("skill slot is malformed"),
    };

    private static byte BombStateByte(string? state) => state switch
    {
        null or BombStates.None => 0,
        BombStates.Floor => 1,
        BombStates.Carried => 2,
        BombStates.Thrown => 3,
        BombStates.Planted => 4,
        _ => throw new InvalidDataException("bomb state is malformed"),
    };

    private static string BombStateName(byte value) => value switch
    {
        0 => BombStates.None,
        1 => BombStates.Floor,
        2 => BombStates.Carried,
        3 => BombStates.Thrown,
        4 => BombStates.Planted,
        _ => throw new InvalidDataException("bomb state is malformed"),
    };

    private static byte BombActionByte(string? action) => action switch
    {
        null or BombActions.None => 0,
        BombActions.Plant => 1,
        BombActions.Defuse => 2,
        _ => throw new InvalidDataException("bomb action is malformed"),
    };

    private static string? BombActionName(byte value) => value switch
    {
        0 => BombActions.None,
        1 => BombActions.Plant,
        2 => BombActions.Defuse,
        _ => throw new InvalidDataException("bomb action is malformed"),
    };

    private static byte SiteByte(string? site) => site switch
    {
        null or "" => 0,
        "A" => 1,
        "B" => 2,
        _ => throw new InvalidDataException("bomb site is malformed"),
    };

    private static string? SiteName(byte value) => value switch
    {
        0 => null,
        1 => "A",
        2 => "B",
        _ => throw new InvalidDataException("bomb site is malformed"),
    };

    private static byte CauseByte(string? cause) => cause switch
    {
        null or "" => 0,
        RoundEndOrder.Objective => 1,
        RoundEndOrder.Elimination => 2,
        RoundEndOrder.Timer => 3,
        _ => throw new InvalidDataException("round-end cause is malformed"),
    };

    private static string? CauseName(byte value) => value switch
    {
        0 => null,
        1 => RoundEndOrder.Objective,
        2 => RoundEndOrder.Elimination,
        3 => RoundEndOrder.Timer,
        _ => throw new InvalidDataException("round-end cause is malformed"),
    };

    private static void WriteStore(ref ByteWriter writer, ProtocolMessage message, bool includeCatalog)
    {
        writer.WriteByte(PhaseByte(message.Phase));
        writer.WriteBool(message.CanBuy == true);
        writer.WriteUInt16((ushort)Math.Clamp(message.CyberCredits ?? 0, 0, ushort.MaxValue));
        writer.WriteUInt16((ushort)Math.Clamp(message.SaveCredits ?? 0, 0, ushort.MaxValue));
        writer.WriteUInt16((ushort)Math.Clamp(message.SaveBonus ?? 0, 0, ushort.MaxValue));
        writer.WriteByte((byte)Math.Clamp(message.ItemSlots ?? 0, 0, RpcProtocol.MaxItemSlots));
        if (includeCatalog)
        {
            var catalog = message.Catalog ?? [];
            if (catalog.Count > RpcProtocol.MaxCatalogItems)
            {
                throw new InvalidDataException("catalog count is malformed");
            }

            writer.WriteByte((byte)catalog.Count);
            foreach (var entry in catalog)
            {
                writer.WriteByte(PlaytestNumbers.ItemByte(entry.Id));
                writer.WriteUInt16((ushort)Math.Clamp(entry.Price, 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp(entry.SellBack, 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp(entry.Health, 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp(entry.BasicAttackDamage, 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.Speed * 100), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.Range * 100), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.DefenseBasic * 100), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.DefenseSkill * 100), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp(entry.AbilityPower, 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.BasicCooldownReduction * 1000), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp((int)Math.Round(entry.SkillCooldownReduction * 1000), 0, ushort.MaxValue));
                writer.WriteUInt16((ushort)Math.Clamp(entry.EnergyGain, 0, ushort.MaxValue));
            }
        }

        var players = message.StorePlayers ?? [];
        if (players.Count > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        writer.WriteByte((byte)players.Count);
        foreach (var player in players)
        {
            writer.WriteInt32(player.PlayerId);
            writer.WriteBool(player.CyberCredits is not null);
            if (player.CyberCredits is not null)
            {
                writer.WriteUInt16((ushort)Math.Clamp(player.CyberCredits.Value, 0, ushort.MaxValue));
            }

            var items = player.Items ?? [];
            if (items.Count > RpcProtocol.MaxItemSlots)
            {
                throw new InvalidDataException("item count is malformed");
            }

            writer.WriteByte((byte)items.Count);
            foreach (var item in items)
            {
                writer.WriteByte(PlaytestNumbers.ItemByte(item));
            }
        }
    }

    private static void ReadStore(ref ByteReader reader, ProtocolMessage message, bool includeCatalog)
    {
        message.Phase = PhaseName(reader.ReadByte());
        message.CanBuy = reader.ReadBool();
        message.CyberCredits = reader.ReadUInt16();
        message.SaveCredits = reader.ReadUInt16();
        message.SaveBonus = reader.ReadUInt16();
        message.ItemSlots = reader.ReadByte();
        if (includeCatalog)
        {
            var catalogCount = reader.ReadByte();
            if (catalogCount > RpcProtocol.MaxCatalogItems)
            {
                throw new InvalidDataException("catalog count is malformed");
            }

            var catalog = new List<CatalogEntry>(catalogCount);
            for (var i = 0; i < catalogCount; i++)
            {
                var id = PlaytestNumbers.ItemId(reader.ReadByte()) ?? "";
                var known = PlaytestNumbers.FindItem(id);
                catalog.Add(new CatalogEntry
                {
                    Id = id,
                    Name = known?.Name,
                    Price = reader.ReadUInt16(),
                    SellBack = reader.ReadUInt16(),
                    Health = reader.ReadUInt16(),
                    BasicAttackDamage = reader.ReadUInt16(),
                    Speed = reader.ReadUInt16() / 100.0,
                    Range = reader.ReadUInt16() / 100.0,
                    DefenseBasic = reader.ReadUInt16() / 100.0,
                    DefenseSkill = reader.ReadUInt16() / 100.0,
                    AbilityPower = reader.ReadUInt16(),
                    BasicCooldownReduction = reader.ReadUInt16() / 1000.0,
                    SkillCooldownReduction = reader.ReadUInt16() / 1000.0,
                    EnergyGain = reader.ReadUInt16(),
                });
            }

            message.Catalog = catalog;
        }

        var playerCount = reader.ReadByte();
        if (playerCount > RpcProtocol.MaxPlayers)
        {
            throw new InvalidDataException("player count is malformed");
        }

        var players = new List<StorePlayer>(playerCount);
        for (var i = 0; i < playerCount; i++)
        {
            var player = new StorePlayer { PlayerId = reader.ReadInt32() };
            if (reader.ReadBool())
            {
                player.CyberCredits = reader.ReadUInt16();
            }

            var itemCount = reader.ReadByte();
            if (itemCount > RpcProtocol.MaxItemSlots)
            {
                throw new InvalidDataException("item count is malformed");
            }

            var items = new List<string>(itemCount);
            for (var j = 0; j < itemCount; j++)
            {
                var id = PlaytestNumbers.ItemId(reader.ReadByte());
                if (id is not null)
                {
                    items.Add(id);
                }
            }

            player.Items = items;
            players.Add(player);
        }

        message.StorePlayers = players;
    }

    private static byte PurchaseByte(string? action) => action switch
    {
        PurchaseActions.Buy => 1,
        PurchaseActions.Sell => 2,
        PurchaseActions.Undo => 3,
        PurchaseActions.Give => 4,
        _ => throw new InvalidDataException("purchase is malformed"),
    };

    private static string PurchaseName(byte value) => value switch
    {
        1 => PurchaseActions.Buy,
        2 => PurchaseActions.Sell,
        3 => PurchaseActions.Undo,
        4 => PurchaseActions.Give,
        _ => throw new InvalidDataException("purchase is malformed"),
    };
}
