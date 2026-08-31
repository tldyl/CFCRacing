using MegaCrit.Sts2.Core.Entities.Relics;

namespace Sts2RacingMod.Sts2RacingMod.Saves;

public class RaceRunSave {
    public int monsterKilled {get; set;}
    public int eliteKilled {get; set;}
    public int bossKilled {get; set;}
    public int eventEntered {get; set;}
    public int ancientVisited {get; set;}
    public int shopEntered {get; set;}
    public int randomPotionDropCall {get; set;}
    public int randomPotionPopulateCall {get; set;}
    public int randomRelicDropped {get; set;}
    public float monsterRarityOdds {get; set;}
    public float eliteRarityOdds {get; set;}
    public float bossRarityOdds {get; set;}
    public float shopRarityOdds {get; set;}
    public float lastEnterTime {get; set;}
    public bool act3BossSlain {get; set;}
    public List<RelicRarity> relicRarityList { get; set; } = [];
}
