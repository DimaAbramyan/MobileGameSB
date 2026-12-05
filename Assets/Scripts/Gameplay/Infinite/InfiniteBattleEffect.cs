using System;
using UnityEngine;

[Serializable]
public abstract class InfiniteBattleEffect
{
    public int strength, remainingBattles, reductionPerBattle;
    public long lastStartedBattle;

    internal bool IsValid(long currentBattle) => strength > 0 && remainingBattles >= 0
        && reductionPerBattle >= 0 && lastStartedBattle >= 0 && lastStartedBattle <= currentBattle;

    internal void Begin(long battle, PlayerController player)
    {
        if (lastStartedBattle == battle) return;
        lastStartedBattle = battle;
        OnBattleStarted(player);
    }

    internal bool Complete(long battle, PlayerController player)
    {
        if (lastStartedBattle != battle) return false;
        OnBattleCompleted(player);
        strength = Math.Max(0, strength - reductionPerBattle);
        return strength == 0 || remainingBattles > 0 && --remainingBattles == 0;
    }

    protected virtual void OnBattleStarted(PlayerController player) { }
    protected virtual void OnBattleCompleted(PlayerController player) { }
}

[Serializable]
public sealed class InfiniteBattleStartBarrierEffect : InfiniteBattleEffect
{
    protected override void OnBattleStarted(PlayerController player) =>
        player.GetLowestHealthShip()?.AddBarrier(ShipBarrierType.Temporary, strength);
}

[Serializable]
public abstract class InfiniteEventBattleEffect : InfiniteEventConsequence
{
    [Min(1)] public int strength = 1;
    [Min(0), Tooltip("Number of completed battles before expiry. Zero means the rest of the run.")]
    public int duration;
    [Min(0)] public int reductionPerBattle;

    protected abstract InfiniteBattleEffect CreateEffect();

    internal override bool TryApply(InfiniteEventContext context, out string reason)
    {
        var effect = CreateEffect();
        effect.strength = strength;
        effect.remainingBattles = duration;
        effect.reductionPerBattle = reductionPerBattle;
        return context.TryAddBattleEffect(effect, out reason);
    }
}

[Serializable]
public sealed class InfiniteEventBattleStartBarrier : InfiniteEventBattleEffect
{
    protected override InfiniteBattleEffect CreateEffect() => new InfiniteBattleStartBarrierEffect();
}
