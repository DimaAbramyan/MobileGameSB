using System;
using System.Collections.Generic;

[Serializable]
public sealed class EvolutionRunBuff : RunBuffDefinition
{
    public const string Key = "evolution";

    public EvolutionRunBuff() : base(Key, "Evolution", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Эволюция" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? "Начиная со следующего боя, каждая победа даёт дополнительное случайное обычное усиление."
        : "Starting with the next battle, every victory grants an additional random common buff.";

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        if (context.CurrentLevel == long.MaxValue)
        {
            reason = "Evolution requires another battle.";
            return false;
        }
        progress.evolutionFromLevel = context.CurrentLevel + 1;
        return true;
    }

    public override bool Validate(RunBuffProgress progress)
        => base.Validate(progress) && progress.evolutionFromLevel >= 2;

    internal static RunBuffDefinition SelectReward(RunBuffCatalog catalog, RunBuffState state, BattleMode mode,
        int seed, long level, Func<RunBuffDefinition, bool> hasMatchingAbility)
    {
        var evolution = state?.buffs?.Find(entry => entry.id == Key);
        if (evolution == null || level < evolution.evolutionFromLevel)
            return null;

        var eligible = new List<RunBuffDefinition>();
        foreach (var definition in catalog.Definitions)
        {
            if (definition.Rarity != ContentRarity.Common || !definition.SupportsMode(mode)
                || state.GetLevel(definition.Id) >= definition.MaximumLevel
                || !definition.CanOffer(null) && hasMatchingAbility?.Invoke(definition) != true)
                continue;
            eligible.Add(definition);
        }
        if (eligible.Count == 0) return null;
        eligible.Sort((left, right) => StringComparer.Ordinal.Compare(left.Id, right.Id));
        var random = new InfiniteRandomStream(unchecked((ulong)(uint)seed ^ 0x45564F4C5554494FUL
            ^ (ulong)level * 0xD6E8FEB86659FD93UL));
        return eligible[(int)(random.Next() % (uint)eligible.Count)];
    }
}
