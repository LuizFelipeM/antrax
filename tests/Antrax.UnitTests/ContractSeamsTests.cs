using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class ContractSeamsTests
{
    [Fact]
    public void ReservedProtocolNamesMatchTheCurrentMessageTypes()
    {
        Assert.Equal("playtest.json", ReservedMatchContract.EconomyPlaytestFile);
        Assert.Equal("playtest-numbers.json", ReservedMatchContract.CharacterPlaytestFile);
        Assert.Equal(PlaytestNumbers.EconomyFileName, ReservedMatchContract.EconomyPlaytestFile);
        Assert.Equal(PlaytestNumbers.FileName, ReservedMatchContract.CharacterPlaytestFile);
        Assert.Contains(MessageTypes.Skill, ReservedMatchContract.ProtocolNames);
        Assert.Contains(MessageTypes.Purchases, ReservedMatchContract.ProtocolNames);
        Assert.Contains(MessageTypes.CyberCredits, ReservedMatchContract.ProtocolNames);
        Assert.Equal(ReservedMatchContract.ClientMessageTypes.Length, ClientMessages.RegisteredTypes.Count);
        foreach (var type in ReservedMatchContract.ClientMessageTypes)
        {
            Assert.Contains(type, ClientMessages.RegisteredTypes);
        }
    }

    [Fact]
    public void ReservedSnapshotAndHudSlotsStayNamed()
    {
        Assert.Contains("skillRmb", ReservedMatchContract.ArenaSnapshotFields);
        Assert.Contains("items", ReservedMatchContract.ArenaSnapshotFields);
        Assert.Contains("shield", ReservedMatchContract.ArenaSnapshotFields);
        Assert.Contains("storePlayers", ReservedMatchContract.StoreSnapshotFields);
        Assert.Contains("skillBar", ReservedMatchContract.HudSlots);
        Assert.Contains("itemRow", ReservedMatchContract.HudSlots);
        Assert.Contains("store", ReservedMatchContract.HudSlots);
    }

    [Fact]
    public void LiveRoundSnapshotStillCarriesSkillAndCombatFields()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var body = driver.Session.ArenaSnapshot().Players.Single(player => player.PlayerId == 1);
        Assert.NotNull(body.Character);
        Assert.NotNull(body.Health);
        Assert.NotNull(body.SkillRmb);
        Assert.NotNull(body.SkillQ);
        Assert.NotNull(body.SkillE);
        Assert.NotNull(body.SkillSpace);
        Assert.NotNull(body.SkillF);
        Assert.NotNull(body.Charges);
        Assert.NotNull(body.Shield);
        Assert.Null(body.Items);
    }
}
