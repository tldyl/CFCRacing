namespace Sts2RacingMod.Sts2RacingMod.Saves;

public class RaceStatSave {
    public ulong inCombatTime { get; set; } //战斗回合内时长，在敌人回合时计时暂停
    public ulong outCombatTime { get; set; }
    public int cardsPlayed { get; set; }
    public ulong act1To2Time { get; set; }
    public ulong act2To3Time { get; set; }
}
