using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Personal cyber credits, item inventories, buy-phase purchases, and round earnings.
/// </summary>
internal sealed class MatchEconomy
{
    private readonly Dictionary<int, Wallet> _wallets = [];
    private readonly Dictionary<string, int> _lossStreak = new(StringComparer.Ordinal);
    private int _planterId;
    private int _defuserId;

    public void Clear()
    {
        _wallets.Clear();
        _lossStreak.Clear();
        _planterId = 0;
        _defuserId = 0;
    }

    public void Remove(int playerId) => _wallets.Remove(playerId);

    public void StartMatch(IEnumerable<int> playerIds)
    {
        Clear();
        foreach (var playerId in playerIds)
        {
            EnsureStarter(playerId);
        }
    }

    public void EnsureStarter(int playerId)
    {
        if (_wallets.ContainsKey(playerId))
        {
            return;
        }

        var start = PlaytestNumbers.Current.Economy.StartingCyberCredits;
        _wallets[playerId] = new Wallet
        {
            CyberCredits = EconomyMath.ClampCash(start, PlaytestNumbers.Current.Economy.CashMaximum),
        };
    }

    public void BeginBuyPhase()
    {
        foreach (var wallet in _wallets.Values)
        {
            wallet.SpentThisPhase = 0;
            wallet.PhasePurchases.Clear();
        }
    }

    public int CreditsOf(int playerId) => WalletOf(playerId).CyberCredits;

    public IReadOnlyList<string> ItemsOf(int playerId) => WalletOf(playerId).Items;

    public ItemLoadout LoadoutOf(int playerId)
    {
        var items = WalletOf(playerId).Items
            .Select(PlaytestNumbers.FindItem)
            .OfType<PlaytestItem>();
        return ItemLoadout.FromItems(items);
    }

    public bool SpentNothing(int playerId) => WalletOf(playerId).SpentThisPhase == 0;

    public int SavePreview(int playerId)
    {
        var wallet = WalletOf(playerId);
        return EconomyMath.ClampCash(wallet.CyberCredits, PlaytestNumbers.Current.Economy.CashMaximum);
    }

    public void ClearItems(int playerId)
    {
        if (_wallets.TryGetValue(playerId, out var wallet))
        {
            wallet.Items.Clear();
            wallet.PhasePurchases.Clear();
        }
    }

    public void NotePlanter(int playerId) => _planterId = playerId;

    public void NoteDefuser(int playerId) => _defuserId = playerId;

    public bool TryPurchase(
        int playerId,
        string? action,
        string? itemId,
        int? targetId,
        string phase,
        Func<int, string?> teamOf,
        out string error)
    {
        if (!MatchPhases.AllowsBuying(phase) && action is PurchaseActions.Buy or PurchaseActions.Undo or PurchaseActions.Give)
        {
            error = "store is closed";
            return false;
        }

        if (action == PurchaseActions.Sell && MatchPhases.AllowsBuying(phase) && WalletOf(playerId).PhasePurchases.Contains(itemId ?? ""))
        {
            error = "undo that purchase in this buy phase";
            return false;
        }

        if (action == PurchaseActions.Sell && phase is MatchPhases.Lobby or MatchPhases.ReturnToLobby)
        {
            error = "store is closed";
            return false;
        }

        return action switch
        {
            PurchaseActions.Buy => TryBuy(playerId, itemId, out error),
            PurchaseActions.Sell => TrySell(playerId, itemId, phase, out error),
            PurchaseActions.Undo => TryUndo(playerId, itemId, out error),
            PurchaseActions.Give => TryGive(playerId, itemId, targetId, teamOf, out error),
            _ => Fail("unknown purchase", out error),
        };
    }

    public void AwardRound(
        string winningTeam,
        string losingTeam,
        IReadOnlyDictionary<int, string?> teams,
        IReadOnlyList<CombatDeath> deaths)
    {
        var economy = PlaytestNumbers.Current.Economy;
        _lossStreak[winningTeam] = 0;
        var losses = _lossStreak.GetValueOrDefault(losingTeam) + 1;
        _lossStreak[losingTeam] = losses;
        var lossPay = Math.Min(economy.LossCap, economy.FirstLoss + ((losses - 1) * economy.LossIncrement));

        foreach (var (playerId, team) in teams)
        {
            EnsureStarter(playerId);
            var pay = team == winningTeam ? economy.RoundWin : lossPay;
            if (SpentNothing(playerId))
            {
                pay += economy.SaveBonus;
            }

            Add(playerId, pay);
        }

        foreach (var death in deaths)
        {
            if (death.KillerId != 0 && teams.ContainsKey(death.KillerId))
            {
                Add(death.KillerId, economy.Kill);
            }

            var assisters = death.AssistIds
                .Where(assistId => assistId != death.KillerId && teams.ContainsKey(assistId))
                .Distinct()
                .OrderBy(assistId => assistId)
                .ToArray();
            if (assisters.Length == 0)
            {
                continue;
            }

            var each = economy.Assist / assisters.Length;
            var remainder = economy.Assist % assisters.Length;
            for (var i = 0; i < assisters.Length; i++)
            {
                Add(assisters[i], each + (i < remainder ? 1 : 0));
            }
        }

        if (_planterId != 0 && teams.ContainsKey(_planterId))
        {
            Add(_planterId, economy.Plant);
        }

        if (_defuserId != 0 && teams.ContainsKey(_defuserId))
        {
            Add(_defuserId, economy.Defuse);
        }

        _planterId = 0;
        _defuserId = 0;
    }

    public ProtocolMessage Snapshot(int viewerId, string phase, Func<int, string?> teamOf, IEnumerable<int> playerIds, bool itemsMessage)
    {
        var viewerTeam = teamOf(viewerId);
        var enemiesSeeItems = phase is MatchPhases.RoundLive or MatchPhases.RoundEnd or MatchPhases.MatchEnd;
        var players = new List<StorePlayer>();
        foreach (var playerId in playerIds.OrderBy(id => id))
        {
            EnsureStarter(playerId);
            var sameTeam = playerId == viewerId || (viewerTeam is not null && teamOf(playerId) == viewerTeam);
            var showItems = sameTeam || enemiesSeeItems;
            players.Add(new StorePlayer
            {
                PlayerId = playerId,
                CyberCredits = sameTeam ? CreditsOf(playerId) : null,
                Items = showItems ? [.. ItemsOf(playerId)] : [],
            });
        }

        return new ProtocolMessage
        {
            Type = itemsMessage ? MessageTypes.Items : MessageTypes.CyberCredits,
            Phase = phase,
            CanBuy = MatchPhases.AllowsBuying(phase),
            CyberCredits = CreditsOf(viewerId),
            SaveCredits = SavePreview(viewerId),
            SaveBonus = SpentNothing(viewerId) ? PlaytestNumbers.Current.Economy.SaveBonus : 0,
            ItemSlots = PlaytestNumbers.Current.Match.ItemSlots,
            Catalog = PlaytestNumbers.Current.Items.Select(CatalogEntry.From).ToList(),
            StorePlayers = players,
        };
    }

    private bool TryBuy(int playerId, string? itemId, out string error)
    {
        var item = PlaytestNumbers.FindItem(itemId);
        if (item is null)
        {
            return Fail("unknown item", out error);
        }

        var wallet = WalletOf(playerId);
        if (wallet.Items.Contains(item.Id))
        {
            return Fail("item already owned", out error);
        }

        if (wallet.Items.Count >= PlaytestNumbers.Current.Match.ItemSlots)
        {
            return Fail("item slots are full", out error);
        }

        if (wallet.CyberCredits < item.Price)
        {
            return Fail("not enough cyber credits", out error);
        }

        wallet.CyberCredits -= item.Price;
        wallet.SpentThisPhase += item.Price;
        wallet.Items.Add(item.Id);
        wallet.PhasePurchases.Add(item.Id);
        error = "";
        return true;
    }

    private bool TrySell(int playerId, string? itemId, string phase, out string error)
    {
        if (phase is MatchPhases.RoundLive)
        {
            return Fail("cannot sell during a live round", out error);
        }

        var item = PlaytestNumbers.FindItem(itemId);
        if (item is null)
        {
            return Fail("unknown item", out error);
        }

        var wallet = WalletOf(playerId);
        if (!wallet.Items.Contains(item.Id))
        {
            return Fail("item not owned", out error);
        }

        wallet.Items.Remove(item.Id);
        wallet.PhasePurchases.Remove(item.Id);
        Add(playerId, item.SellBack);
        error = "";
        return true;
    }

    private bool TryUndo(int playerId, string? itemId, out string error)
    {
        var item = PlaytestNumbers.FindItem(itemId);
        if (item is null)
        {
            return Fail("unknown item", out error);
        }

        var wallet = WalletOf(playerId);
        if (!wallet.PhasePurchases.Contains(item.Id) || !wallet.Items.Contains(item.Id))
        {
            return Fail("nothing to undo", out error);
        }

        wallet.Items.Remove(item.Id);
        wallet.PhasePurchases.Remove(item.Id);
        wallet.CyberCredits = EconomyMath.ClampCash(wallet.CyberCredits + item.Price, PlaytestNumbers.Current.Economy.CashMaximum);
        wallet.SpentThisPhase = Math.Max(0, wallet.SpentThisPhase - item.Price);
        error = "";
        return true;
    }

    private bool TryGive(int playerId, string? itemId, int? targetId, Func<int, string?> teamOf, out string error)
    {
        if (targetId is null || targetId == playerId)
        {
            return Fail("give requires a teammate", out error);
        }

        var giverTeam = teamOf(playerId);
        var receiverTeam = teamOf(targetId.Value);
        if (giverTeam is null || receiverTeam is null || giverTeam != receiverTeam)
        {
            return Fail("can only give to a teammate", out error);
        }

        var item = PlaytestNumbers.FindItem(itemId);
        if (item is null)
        {
            return Fail("unknown item", out error);
        }

        var giver = WalletOf(playerId);
        var receiver = WalletOf(targetId.Value);
        if (!giver.Items.Contains(item.Id))
        {
            return Fail("item not owned", out error);
        }

        if (receiver.Items.Contains(item.Id))
        {
            return Fail("teammate already owns that item", out error);
        }

        if (receiver.Items.Count >= PlaytestNumbers.Current.Match.ItemSlots)
        {
            return Fail("teammate item slots are full", out error);
        }

        giver.Items.Remove(item.Id);
        giver.PhasePurchases.Remove(item.Id);
        receiver.Items.Add(item.Id);
        error = "";
        return true;
    }

    private void Add(int playerId, int amount)
    {
        var wallet = WalletOf(playerId);
        wallet.CyberCredits = EconomyMath.ClampCash(wallet.CyberCredits + amount, PlaytestNumbers.Current.Economy.CashMaximum);
    }

    private Wallet WalletOf(int playerId)
    {
        EnsureStarter(playerId);
        return _wallets[playerId];
    }

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }

    private sealed class Wallet
    {
        public int CyberCredits { get; set; }

        public int SpentThisPhase { get; set; }

        public List<string> Items { get; } = [];

        public HashSet<string> PhasePurchases { get; } = new(StringComparer.Ordinal);
    }
}

internal readonly record struct CombatDeath(int VictimId, int KillerId, IReadOnlyList<int> AssistIds);
