using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Client message dispatch. Each handler owns the fields that message may carry.
/// A new command registers a handler instead of adding a case to Program.
/// </summary>
internal static class ClientMessages
{
    private static readonly Dictionary<string, Func<ClientMessageContext, ProtocolMessage, Task<bool>>> Handlers =
        new(StringComparer.Ordinal)
        {
            [MessageTypes.Join] = HandleJoinAsync,
            [MessageTypes.Ping] = HandlePingAsync,
            [MessageTypes.Session] = HandleSessionAsync,
            [MessageTypes.Ready] = HandleReadyAsync,
            [MessageTypes.Unready] = HandleReadyAsync,
            [MessageTypes.Lobby] = HandleLobbyAsync,
            [MessageTypes.Phase] = HandlePhaseAsync,
            [MessageTypes.Timer] = HandleTimerAsync,
            [MessageTypes.Sides] = HandleSidesAsync,
            [MessageTypes.Score] = HandleScoreAsync,
            [MessageTypes.Move] = HandleMoveAsync,
            [MessageTypes.Aim] = HandleAimAsync,
            [MessageTypes.Arena] = HandleArenaAsync,
            [MessageTypes.Character] = HandleCombatAsync,
            [MessageTypes.Attack] = HandleCombatAsync,
            [MessageTypes.Skill] = HandleCombatAsync,
            [MessageTypes.Combat] = HandleCombatAsync,
            [MessageTypes.CyberCredits] = HandleStoreQueryAsync,
            [MessageTypes.Items] = HandleStoreQueryAsync,
            [MessageTypes.Purchases] = HandlePurchasesAsync,
            [MessageTypes.Bomb] = HandleBombAsync,
            [MessageTypes.BombThrow] = HandleBombAsync,
            [MessageTypes.BombPlant] = HandleBombAsync,
            [MessageTypes.BombDefuse] = HandleBombAsync,
        };

    public static IReadOnlyCollection<string> RegisteredTypes => Handlers.Keys;

    /// <summary>
    /// Returns true when the connection should close, which currently happens
    /// only after a refused join code.
    /// </summary>
    public static async Task<bool> DispatchAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (message.JoinCode is not null && message.Type != MessageTypes.Join)
        {
            await SendErrorAsync(context, "joinCode is only allowed on join").ConfigureAwait(false);
            return false;
        }

        if (message.ReconnectToken is not null && message.Type != MessageTypes.Join)
        {
            await SendErrorAsync(context, "reconnectToken is only allowed on join").ConfigureAwait(false);
            return false;
        }

        if (!Handlers.TryGetValue(message.Type, out var handler))
        {
            await SendErrorAsync(context, $"unknown type '{message.Type}'").ConfigureAwait(false);
            return false;
        }

        return await handler(context, message).ConfigureAwait(false);
    }

    private static async Task<bool> HandleJoinAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (TryRejectClientControl(message, out var joinControlError))
        {
            await SendErrorAsync(context, joinControlError).ConfigureAwait(false);
            return false;
        }

        if (context.JoinCode is not null && !JoinCodeMatches(context.JoinCode, message.JoinCode))
        {
            await SendErrorAsync(context, "invalid join code").ConfigureAwait(false);
            await context.Channel.FlushAsync(context.CancellationToken).ConfigureAwait(false);
            Console.WriteLine($"JOIN_REFUSED playerId={context.PlayerId} reason=join-code count={context.Session.Count}");
            Console.Out.Flush();
            return true;
        }

        var name = message.Name ?? "";
        var joinAttempt = JoinAttempt.AlreadyJoined;
        var candidateId = 0;
        var reconnected = context.PlayerIds.TryReconnect(context.Session, message.ReconnectToken, out candidateId, out joinAttempt);
        if (reconnected && joinAttempt == JoinAttempt.AlreadyJoined)
        {
            await SendErrorAsync(context, "already connected").ConfigureAwait(false);
            Console.WriteLine($"JOIN_REFUSED playerId={context.PlayerId} reason=connected count={context.Session.Count}");
            Console.Out.Flush();
            return false;
        }

        if (!reconnected)
        {
            context.PlayerIds.TryJoin(context.Session, name, out candidateId, out joinAttempt);
        }

        if (joinAttempt == JoinAttempt.Full)
        {
            await SendErrorAsync(context, "lobby is full").ConfigureAwait(false);
            Console.WriteLine($"JOIN_REFUSED playerId={context.PlayerId} reason=full count={context.Session.Count}");
            Console.Out.Flush();
            return false;
        }

        if (joinAttempt == JoinAttempt.NameTaken)
        {
            await SendErrorAsync(context, "name already in use").ConfigureAwait(false);
            Console.WriteLine($"JOIN_REFUSED playerId={context.PlayerId} reason=name count={context.Session.Count}");
            Console.Out.Flush();
            return false;
        }

        context.PlayerId = candidateId;
        context.Joined = true;
        context.JoinedClients.Add(context.PlayerId, context.Channel);
        var ackName = context.Session.Snapshot().Single(player => player.PlayerId == context.PlayerId).Name;
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.JoinAck,
                Ok = true,
                PlayerId = context.PlayerId,
                Name = ackName,
                ReconnectToken = context.Session.TokenOf(context.PlayerId),
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"JOIN_ACK playerId={context.PlayerId} name={ackName} count={context.Session.Count}");
        var afterJoin = context.Session.LobbySnapshot();
        if (afterJoin.Phase == LobbyPhases.Started)
        {
            var latePlayer = afterJoin.Players.Single(player => player.PlayerId == context.PlayerId);
            var conquer = afterJoin.Players.Count(player => player.Side == LobbySides.Conquer);
            var protect = afterJoin.Players.Count(player => player.Side == LobbySides.Protect);
            if (reconnected)
            {
                Console.WriteLine(
                    $"RECONNECT playerId={context.PlayerId} side={latePlayer.Side} count={afterJoin.Players.Count} canPlay={latePlayer.CanPlay}");
            }
            else
            {
                Console.WriteLine(
                    $"LATE_JOIN playerId={context.PlayerId} side={latePlayer.Side} count={afterJoin.Players.Count} conquer={conquer} protect={protect} canPlay={latePlayer.CanPlay}");
            }
        }

        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandlePingAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "ping").ConfigureAwait(false);
            return false;
        }

        if (TryRejectClientControl(message, out var pingControlError))
        {
            await SendErrorAsync(context, pingControlError).ConfigureAwait(false);
            return false;
        }

        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Pong,
                Id = message.Id,
                PlayerId = context.PlayerId,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"PONG playerId={context.PlayerId} id={message.Id}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleSessionAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "session").ConfigureAwait(false);
            return false;
        }

        if (message.Players is not null)
        {
            await SendErrorAsync(context, "client cannot set session membership").ConfigureAwait(false);
            return false;
        }

        if (TryRejectClientControl(message, out var sessionControlError))
        {
            await SendErrorAsync(context, sessionControlError).ConfigureAwait(false);
            return false;
        }

        var players = context.Session.Snapshot();
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.SessionState,
                Players = players,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"SESSION_STATE playerId={context.PlayerId} count={players.Count}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleReadyAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, message.Type).ConfigureAwait(false);
            return false;
        }

        if (message.Players is not null)
        {
            await SendErrorAsync(context, "client cannot set session membership").ConfigureAwait(false);
            return false;
        }

        if (TryRejectClientControl(message, out var readyControlError))
        {
            await SendErrorAsync(context, readyControlError).ConfigureAwait(false);
            return false;
        }

        var wantReady = message.Type == MessageTypes.Ready;
        if (!context.Session.TrySetReady(context.PlayerId, wantReady, out var readyError, out var started))
        {
            await SendErrorAsync(context, readyError ?? "ready rejected").ConfigureAwait(false);
            return false;
        }

        var afterReady = context.Session.LobbySnapshot();
        await SendLobbyStateAsync(context, afterReady).ConfigureAwait(false);
        Console.WriteLine(
            $"LOBBY_READY playerId={context.PlayerId} ready={wantReady} phase={afterReady.Phase} count={afterReady.Players.Count}");
        if (started)
        {
            LogMatchStart(afterReady);
        }

        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleLobbyAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "lobby").ConfigureAwait(false);
            return false;
        }

        if (message.Players is not null)
        {
            await SendErrorAsync(context, "client cannot set session membership").ConfigureAwait(false);
            return false;
        }

        if (TryRejectClientControl(message, out var lobbyControlError))
        {
            await SendErrorAsync(context, lobbyControlError).ConfigureAwait(false);
            return false;
        }

        var lobby = context.Session.LobbySnapshot();
        await SendLobbyStateAsync(context, lobby).ConfigureAwait(false);
        Console.WriteLine($"LOBBY_STATE playerId={context.PlayerId} phase={lobby.Phase} count={lobby.Players.Count}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandlePhaseAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!await TryBeginJoinedQueryAsync(context, message, "phase").ConfigureAwait(false))
        {
            return false;
        }

        var phase = context.Session.PhaseSnapshot();
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Phase,
                Phase = phase.Phase,
                CanFight = phase.CanFight,
                Round = phase.Round,
                Side = phase.LastRoundWinner,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"PHASE_STATE playerId={context.PlayerId} phase={phase.Phase} round={phase.Round} canFight={phase.CanFight}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleTimerAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!await TryBeginJoinedQueryAsync(context, message, "timer").ConfigureAwait(false))
        {
            return false;
        }

        var remaining = context.Session.RemainingSeconds(context.Session.Clock.PhaseNow());
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Timer,
                Timer = remaining,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"TIMER_STATE playerId={context.PlayerId} timer={remaining}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleSidesAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!await TryBeginJoinedQueryAsync(context, message, "sides").ConfigureAwait(false))
        {
            return false;
        }

        var sides = context.Session.SidesSnapshot();
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Sides,
                Players = sides.Players,
                Swapped = sides.Swapped,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"SIDES_STATE playerId={context.PlayerId} swapped={sides.Swapped} count={sides.Players.Count}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleScoreAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!await TryBeginJoinedQueryAsync(context, message, "score").ConfigureAwait(false))
        {
            return false;
        }

        var score = context.Session.ScoreSnapshot();
        await context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Score,
                ConquerScore = score.ConquerScore,
                ProtectScore = score.ProtectScore,
            },
            context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"SCORE_STATE playerId={context.PlayerId} conquerScore={score.ConquerScore} protectScore={score.ProtectScore}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleMoveAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "move").ConfigureAwait(false);
            return false;
        }

        if (TryRejectOwnedFields(message, MoveFields, out var moveReject))
        {
            await SendErrorAsync(context, moveReject).ConfigureAwait(false);
            return false;
        }

        if (!context.Session.TryMove(
                context.PlayerId,
                message.W == true,
                message.A == true,
                message.S == true,
                message.D == true,
                out var moveError))
        {
            await SendErrorAsync(context, moveError).ConfigureAwait(false);
            return false;
        }

        Console.WriteLine($"MOVE playerId={context.PlayerId} w={message.W == true} a={message.A == true} s={message.S == true} d={message.D == true}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleAimAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "aim").ConfigureAwait(false);
            return false;
        }

        if (TryRejectOwnedFields(message, AimFields, out var aimReject))
        {
            await SendErrorAsync(context, aimReject).ConfigureAwait(false);
            return false;
        }

        if (message.AimX is null || message.AimY is null)
        {
            await SendErrorAsync(context, "aim requires mouse aim").ConfigureAwait(false);
            return false;
        }

        if (!context.Session.TryAim(context.PlayerId, message.AimX.Value, message.AimY.Value, out var aimError))
        {
            await SendErrorAsync(context, aimError).ConfigureAwait(false);
            return false;
        }

        Console.WriteLine($"AIM playerId={context.PlayerId} aimX={message.AimX} aimY={message.AimY}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleArenaAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "arena").ConfigureAwait(false);
            return false;
        }

        if (TryRejectOwnedFields(message, QueryFields, out var arenaReject))
        {
            await SendErrorAsync(context, arenaReject).ConfigureAwait(false);
            return false;
        }

        await context.Channel.SendAsync(SnapshotMessages.Arena(context.Session, push: false), context.CancellationToken).ConfigureAwait(false);
        var arena = context.Session.ArenaSnapshot();
        Console.WriteLine($"ARENA_STATE playerId={context.PlayerId} phase={arena.Phase} count={arena.Players.Count}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleCombatAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, message.Type).ConfigureAwait(false);
            return false;
        }

        var allowed = message.Type switch
        {
            MessageTypes.Attack => AttackFields,
            MessageTypes.Skill => SkillFields,
            MessageTypes.Character => CharacterFields,
            _ => QueryFields,
        };
        if (TryRejectOwnedFields(message, allowed, out var combatReject))
        {
            await SendErrorAsync(context, combatReject).ConfigureAwait(false);
            return false;
        }

        var accepted = message.Type switch
        {
            MessageTypes.Character => context.Session.TryPickCharacter(context.PlayerId, message.Character, out combatReject),
            MessageTypes.Attack => context.Session.TryAttack(context.PlayerId, message.AimX, message.AimY, out combatReject),
            MessageTypes.Skill => context.Session.TrySkill(context.PlayerId, message.Slot, message.AimX, message.AimY, message.Held, out combatReject),
            _ => true,
        };
        if (!accepted)
        {
            await SendErrorAsync(context, combatReject).ConfigureAwait(false);
            return false;
        }

        await context.Channel.SendAsync(SnapshotMessages.Combat(context.Session, push: false), context.CancellationToken).ConfigureAwait(false);
        if (message.Type != MessageTypes.Combat)
        {
            Console.WriteLine($"COMBAT_INTENT playerId={context.PlayerId} type={message.Type} character={message.Character ?? "-"} slot={message.Slot ?? "-"}");
            Console.Out.Flush();
        }

        return false;
    }

    private static async Task<bool> HandleStoreQueryAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, message.Type).ConfigureAwait(false);
            return false;
        }

        if (TryRejectOwnedFields(message, QueryFields, out var storeQueryReject))
        {
            await SendErrorAsync(context, storeQueryReject).ConfigureAwait(false);
            return false;
        }

        var storeView = context.Session.StoreSnapshot(context.PlayerId, itemsMessage: message.Type == MessageTypes.Items);
        if (storeView.Type == MessageTypes.Error)
        {
            await SendErrorAsync(context, storeView.Error ?? "join required before items").ConfigureAwait(false);
            return false;
        }

        storeView.Type = message.Type;
        await context.Channel.SendAsync(storeView, context.CancellationToken).ConfigureAwait(false);
        return false;
    }

    private static async Task<bool> HandlePurchasesAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, "purchases").ConfigureAwait(false);
            return false;
        }

        if (TryRejectOwnedFields(message, PurchaseFields, out var purchaseReject))
        {
            await SendErrorAsync(context, purchaseReject).ConfigureAwait(false);
            return false;
        }

        if (!context.Session.TryPurchase(context.PlayerId, message.Purchase, message.Item, message.TargetId, out var purchaseError))
        {
            await SendErrorAsync(context, purchaseError).ConfigureAwait(false);
            return false;
        }

        var afterPurchase = context.Session.StoreSnapshot(context.PlayerId, itemsMessage: true);
        afterPurchase.Type = MessageTypes.Purchases;
        await context.Channel.SendAsync(afterPurchase, context.CancellationToken).ConfigureAwait(false);
        Console.WriteLine($"PURCHASE playerId={context.PlayerId} action={message.Purchase} item={message.Item} target={message.TargetId?.ToString() ?? "-"} credits={afterPurchase.CyberCredits}");
        Console.Out.Flush();
        return false;
    }

    private static async Task<bool> HandleBombAsync(ClientMessageContext context, ProtocolMessage message)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, message.Type).ConfigureAwait(false);
            return false;
        }

        var allowed = message.Type is MessageTypes.BombPlant or MessageTypes.BombDefuse ? HoldFields : QueryFields;
        if (TryRejectOwnedFields(message, allowed, out var bombReject))
        {
            await SendErrorAsync(context, bombReject).ConfigureAwait(false);
            return false;
        }

        var bombAccepted = message.Type switch
        {
            MessageTypes.BombThrow => context.Session.TryThrowBomb(context.PlayerId, out bombReject),
            MessageTypes.BombPlant => context.Session.TryHoldBomb(context.PlayerId, BombActions.Plant, message.Held, out bombReject),
            MessageTypes.BombDefuse => context.Session.TryHoldBomb(context.PlayerId, BombActions.Defuse, message.Held, out bombReject),
            _ => true,
        };
        if (!bombAccepted)
        {
            await SendErrorAsync(context, bombReject).ConfigureAwait(false);
            return false;
        }

        var bomb = SnapshotMessages.Bomb(context.Session, push: false);
        await context.Channel.SendAsync(bomb, context.CancellationToken).ConfigureAwait(false);
        if (message.Type != MessageTypes.Bomb)
        {
            Console.WriteLine($"BOMB_INTENT playerId={context.PlayerId} type={message.Type} held={message.Held?.ToString() ?? "-"} state={bomb.BombState} action={bomb.BombAction}");
            Console.Out.Flush();
        }

        return false;
    }

    private static readonly MessageFieldAllow QueryFields = new();
    private static readonly MessageFieldAllow MoveFields = new() { Move = true };
    private static readonly MessageFieldAllow AimFields = new() { Aim = true };
    private static readonly MessageFieldAllow AttackFields = new() { Aim = true };
    private static readonly MessageFieldAllow SkillFields = new() { Aim = true, Held = true, Slot = true };
    private static readonly MessageFieldAllow CharacterFields = new() { Character = true };
    private static readonly MessageFieldAllow HoldFields = new() { Held = true };
    private static readonly MessageFieldAllow PurchaseFields = new() { Purchase = true };

    private static async Task<bool> TryBeginJoinedQueryAsync(ClientMessageContext context, ProtocolMessage message, string action)
    {
        if (!context.Joined)
        {
            await SendJoinRequiredAsync(context, action).ConfigureAwait(false);
            return false;
        }

        if (message.Players is not null)
        {
            await SendErrorAsync(context, "client cannot set session membership").ConfigureAwait(false);
            return false;
        }

        if (TryRejectClientControl(message, out var error))
        {
            await SendErrorAsync(context, error).ConfigureAwait(false);
            return false;
        }

        return true;
    }

    private static bool TryRejectClientControl(ProtocolMessage message, out string error)
    {
        if (message.PlayerId is not null)
        {
            error = "client cannot choose playerId";
            return true;
        }

        if (message.Side is not null)
        {
            error = "client cannot choose side";
            return true;
        }

        if (message.Ready is not null)
        {
            error = "client cannot set ready state on this message";
            return true;
        }

        if (message.Phase is not null)
        {
            error = "client cannot set lobby phase";
            return true;
        }

        if (message.Timer is not null)
        {
            error = "client cannot set timer";
            return true;
        }

        if (message.ConquerScore is not null || message.ProtectScore is not null)
        {
            error = "client cannot set score";
            return true;
        }

        if (message.CanFight is not null)
        {
            error = "client cannot set fight permission";
            return true;
        }

        if (message.Round is not null)
        {
            error = "client cannot set round";
            return true;
        }

        if (message.Swapped is not null)
        {
            error = "client cannot set side swap";
            return true;
        }

        if (TryRejectOwnedFields(message, QueryFields, out error))
        {
            return true;
        }

        error = "";
        return false;
    }

    private static bool TryRejectOwnedFields(ProtocolMessage message, MessageFieldAllow allowed, out string error)
    {
        if (message.PlayerId is not null)
        {
            error = "client cannot choose playerId";
            return true;
        }

        if (message.Side is not null)
        {
            error = "client cannot choose side";
            return true;
        }

        if (message.X is not null || message.Y is not null)
        {
            error = "client cannot set position";
            return true;
        }

        if (message.OnMap is not null)
        {
            error = "client cannot set who is on the map";
            return true;
        }

        if (message.Players is not null)
        {
            error = "client cannot set session membership";
            return true;
        }

        if (!allowed.Move && (message.W is not null || message.A is not null || message.S is not null || message.D is not null))
        {
            error = "client cannot send movement intent on this message";
            return true;
        }

        if (!allowed.Aim && (message.AimX is not null || message.AimY is not null))
        {
            error = "client cannot set aim on this message";
            return true;
        }

        if (message.Health is not null
            || message.MaxHealth is not null
            || message.Alive is not null
            || message.Cooldown is not null
            || message.AttackCount is not null
            || message.Damage is not null
            || message.Projectiles is not null
            || message.RoundEndCause is not null)
        {
            error = "client cannot set combat state";
            return true;
        }

        if (message.BombState is not null
            || message.CarrierId is not null
            || message.SiteId is not null
            || message.BombAction is not null
            || message.ActorId is not null
            || message.ProgressMs is not null
            || message.SecureMs is not null)
        {
            error = "client cannot set bomb state";
            return true;
        }

        if (message.Held is not null && !allowed.Held)
        {
            error = "client cannot send a hold on this message";
            return true;
        }

        if (message.Character is not null && !allowed.Character)
        {
            error = "client cannot pick a character on this message";
            return true;
        }

        if (message.Slot is not null && !allowed.Slot)
        {
            error = "client cannot send a skill slot on this message";
            return true;
        }

        if (TryRejectStoreFields(message, allowed.Purchase, out error))
        {
            return true;
        }

        if (message.Phase is not null
            || message.Timer is not null
            || message.ConquerScore is not null
            || message.ProtectScore is not null
            || message.CanFight is not null
            || message.Round is not null
            || message.Swapped is not null
            || message.Ready is not null)
        {
            error = "client cannot set match state";
            return true;
        }

        error = "";
        return false;
    }

    private static bool TryRejectStoreFields(ProtocolMessage message, bool purchase, out string error)
    {
        if (message.CyberCredits is not null
            || message.SaveCredits is not null
            || message.SaveBonus is not null
            || message.CanBuy is not null
            || message.ItemSlots is not null
            || message.Catalog is not null
            || message.StorePlayers is not null)
        {
            error = "client cannot set store state";
            return true;
        }

        if (!purchase && (message.Purchase is not null || message.Item is not null || message.TargetId is not null))
        {
            error = "client cannot send a purchase on this message";
            return true;
        }

        error = "";
        return false;
    }

    private static Task SendLobbyStateAsync(ClientMessageContext context, LobbySnapshot lobby)
    {
        return context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.LobbyState,
                Phase = lobby.Phase,
                Players = lobby.Players,
            },
            context.CancellationToken);
    }

    internal static void LogMatchStart(LobbySnapshot lobby)
    {
        var conquer = lobby.Players.Count(player => player.Side == LobbySides.Conquer);
        var protect = lobby.Players.Count(player => player.Side == LobbySides.Protect);
        Console.WriteLine($"MATCH_START count={lobby.Players.Count} conquer={conquer} protect={protect}");
    }

    private static Task SendJoinRequiredAsync(ClientMessageContext context, string action)
    {
        return SendErrorAsync(context, $"join required before {action}");
    }

    private static Task SendErrorAsync(ClientMessageContext context, string error)
    {
        return context.Channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Error,
                Error = error,
            },
            context.CancellationToken);
    }

    private static bool JoinCodeMatches(string expected, string? offered)
    {
        var trimmed = offered?.Trim() ?? "";
        var expectedBytes = System.Text.Encoding.UTF8.GetBytes(expected);
        var offeredBytes = System.Text.Encoding.UTF8.GetBytes(trimmed);
        var expectedHash = System.Security.Cryptography.SHA256.HashData(expectedBytes);
        var offeredHash = System.Security.Cryptography.SHA256.HashData(offeredBytes);
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedHash, offeredHash);
    }

    private sealed class MessageFieldAllow
    {
        public bool Move { get; init; }

        public bool Aim { get; init; }

        public bool Held { get; init; }

        public bool Character { get; init; }

        public bool Slot { get; init; }

        public bool Purchase { get; init; }
    }
}

internal sealed class ClientMessageContext
{
    public required IMessageChannel Channel { get; init; }

    public required GameSession Session { get; init; }

    public required JoinedClients JoinedClients { get; init; }

    public required PlayerIds PlayerIds { get; init; }

    public required CancellationToken CancellationToken { get; init; }

    public string? JoinCode { get; init; }

    public int PlayerId { get; set; }

    public bool Joined { get; set; }
}
