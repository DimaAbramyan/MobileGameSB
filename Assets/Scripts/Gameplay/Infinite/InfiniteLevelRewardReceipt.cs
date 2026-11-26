using System;

[Serializable]
public sealed class InfiniteLevelRewardReceipt
{
    public bool settled;
    public int baseGold, adventurerMetal, adventurerGold;
    public string evolutionBuffId;
    public int evolutionBuffLevel;
    public bool HasAdventurerReward => adventurerMetal > 0 || adventurerGold > 0;
    public bool HasEvolutionReward => !string.IsNullOrEmpty(evolutionBuffId);
    internal bool IsValid(RunBuffCatalog catalog, RunBuffState state)
        => baseGold >= 0 && adventurerMetal >= 0 && adventurerGold >= 0
            && (!HasEvolutionReward ? evolutionBuffLevel == 0
                : evolutionBuffLevel > 0 && catalog.TryGet(evolutionBuffId, out var definition)
                    && definition.Rarity == ContentRarity.Common && state?.GetLevel(evolutionBuffId) >= evolutionBuffLevel);

    internal static InfiniteLevelRewardReceipt Grant(InfiniteRunState run, RunBuffCatalog catalog, ResourceSaveData resources,
        Func<RunBuffDefinition, bool> hasMatchingAbility)
    {
        decimal fraction = catalog.GetAdventurerBonusFraction(run.runBuffs, run.level.anomalyPlan);
        var result = new InfiniteLevelRewardReceipt { settled = true };
        result.baseGold = AddRounded(run.level.baseGoldReward, ref resources.gold);
        result.adventurerMetal = AddRounded(run.levelMetalCollected * fraction, ref resources.metal);
        result.adventurerGold = AddRounded(run.level.baseGoldReward * fraction, ref resources.gold);
        var bonus = EvolutionRunBuff.SelectReward(catalog, run.runBuffs, BattleMode.Infinite,
            run.runSeed, run.currentLevelIndex, hasMatchingAbility);
        if (bonus != null && catalog.TryAdvance(bonus, run.runBuffs, run.runSeed, false,
            run.currentLevelIndex, run.currentLevelIndex, out var updated, out _))
        {
            run.runBuffs = updated;
            result.evolutionBuffId = bonus.Id;
            result.evolutionBuffLevel = updated.GetLevel(bonus.Id);
        }
        return result;
    }

    private static int AddRounded(decimal amount, ref int balance)
    {
        // As with metal pickups, credit only whole units and respect the wallet's integer capacity.
        int credited = (int)Math.Min(decimal.Truncate(amount), int.MaxValue - balance);
        balance += credited;
        return credited;
    }
}
