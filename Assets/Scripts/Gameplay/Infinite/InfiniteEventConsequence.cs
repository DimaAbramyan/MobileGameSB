using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

[Serializable]
public abstract class InfiniteEventConsequence
{
    internal abstract bool TryApply(InfiniteEventContext context, out string reason);
    internal virtual LocalizedString ShipTargetDescription(RunBuffCatalog catalog) => null;
    internal virtual bool CanTarget(ParentShip ship, RunBuffCatalog catalog) => ship != null && !ship.IsDestroyed;
}

[Serializable]
public sealed class InfiniteEventSectorModifiers : InfiniteEventConsequence
{
    public List<InfiniteSectorModifier> modifiers = new();

    internal override bool TryApply(InfiniteEventContext context, out string reason)
        => context.TryQueueSectorModifiers(modifiers, out reason);
}

[Serializable]
public sealed class InfiniteEventResources : InfiniteEventConsequence
{
    [Tooltip("Positive values grant resources. Negative values require and spend resources.")]
    public int metal, gold, chips;

    internal override bool TryApply(InfiniteEventContext context, out string reason)
        => PlayerResourceWallet.TryApplyDelta(context.Profile.resources, metal, gold, chips, out reason);
}

[Serializable]
public sealed class InfiniteEventRunBuff : InfiniteEventConsequence
{
    [Tooltip("Leave empty to choose an eligible buff of the selected rarity.")]
    public string buffId;
    public ContentRarity rarity;
    [Tooltip("Ask the player to choose a ship for an explicit ship-targeted buff ID.")]
    public bool chooseShip;

    internal override LocalizedString ShipTargetDescription(RunBuffCatalog catalog)
        => chooseShip && catalog.TryGet(buffId, out var definition) ? definition.ShipTargetDescription : null;

    internal override bool CanTarget(ParentShip ship, RunBuffCatalog catalog)
        => catalog.TryGet(buffId, out var definition) && definition.CanTargetShip(ship);

    internal override bool TryApply(InfiniteEventContext context, out string reason)
        => context.TryGrantBuff(buffId, rarity, out reason, chooseShip);
}

[Serializable]
public sealed class InfiniteEventBlueprint : InfiniteEventConsequence
{
    public CraftContentDefinition blueprint;

    internal override bool TryApply(InfiniteEventContext context, out string reason)
    {
        bool granted = FragmentRewardService.TryGrantBlueprint(context.Profile.content, blueprint);
        reason = granted ? null : "This blueprint is unavailable or already complete.";
        return granted;
    }
}

public enum InfiniteEventShipTarget { Active, First, Second, Choose }

[Serializable]
public sealed class InfiniteEventHull : InfiniteEventConsequence
{
    public InfiniteEventShipTarget target;
    [Tooltip("Positive values repair hull. Negative values damage hull directly, leaving at least 1 HP.")]
    public int amount;
    internal override LocalizedString ShipTargetDescription(RunBuffCatalog catalog)
        => target == InfiniteEventShipTarget.Choose ? ShipSelection.Text(amount < 0 ? "damage" : "repair", Math.Abs((long)amount)) : null;

    internal override bool TryApply(InfiniteEventContext context, out string reason)
        => context.TryChangeHull(target, amount, out reason);
}

internal sealed class InfiniteEventContext
{
    private readonly WaveCheckpointData checkpoint;
    private readonly RunBuffCatalog catalog;
    private readonly Func<RunBuffDefinition, RunBuffState, bool> canOffer;
    private InfiniteRandomStream random;
    private RunBuffModifiers modifiers;
    private readonly int selectedSlot;
    internal ProgressionSaveData Profile { get; }
    internal InfiniteEventState Local => checkpoint.infinite.activeEvent;

    internal InfiniteEventContext(ProgressionSaveData profile, WaveCheckpointData checkpoint, RunBuffCatalog catalog,
        int seed, Func<RunBuffDefinition, RunBuffState, bool> canOffer, int selectedSlot = -1)
    {
        Profile = profile;
        this.checkpoint = checkpoint;
        this.catalog = catalog;
        this.canOffer = canOffer;
        this.selectedSlot = selectedSlot;
        random = new InfiniteRandomStream(unchecked((uint)seed ^ ((ulong)Local.Revision << 32) ^ 0x4556454E54535445UL));
        modifiers = GetModifiers(checkpoint.infinite.runBuffs);
    }

    internal bool TryAddBattleEffect(InfiniteBattleEffect effect, out string reason)
    {
        var run = checkpoint.infinite;
        reason = "Invalid battle effect.";
        if (!effect.IsValid(run.currentLevelIndex)) return false;
        (run.battleEffects ??= new()).Add(effect);
        reason = null;
        return true;
    }

    internal bool TryQueueSectorModifiers(IReadOnlyList<InfiniteSectorModifier> modifiers, out string reason)
        => checkpoint.infinite.TryQueueSectorModifiers(modifiers, out reason);

    internal int Next(int count) => (int)(random.Next() % (ulong)count);

    internal bool TryChangeHull(InfiniteEventShipTarget target, int amount, out string reason)
    {
        var player = checkpoint.player;
        int slot = target switch
        {
            InfiniteEventShipTarget.Active => player.activeSlot,
            InfiniteEventShipTarget.First => 0,
            InfiniteEventShipTarget.Second => 1,
            InfiniteEventShipTarget.Choose => selectedSlot,
            _ => -1
        };
        reason = "The selected ship is unavailable.";
        if ((uint)slot >= (uint)player.ships.Length || player.ships[slot].destroyed) return false;
        var ship = player.ships[slot];
        ship.health = Mathf.Clamp(ship.health + amount, Mathf.Min(1f, ship.health), ship.maxHealth * modifiers.Hull);
        reason = null;
        return true;
    }

    internal bool TryGrantBuff(string id, ContentRarity rarity, out string reason, bool chooseShip = false)
    {
        reason = "This effect requires an explicit ship-targeted enhancement.";
        if (chooseShip && (!catalog.TryGet(id, out var selected) || selected.ShipTargetDescription == null)) return false;
        var run = checkpoint.infinite;
        var eligible = new List<RunBuffState>();
        int seed = unchecked((int)random.Next());
        foreach (var definition in catalog.Definitions)
        {
            if (string.IsNullOrWhiteSpace(id) ? definition.Rarity != rarity : definition.Id != id) continue;
            if (!canOffer(definition, run.runBuffs)) continue;
            int target = chooseShip ? selectedSlot : -1;
            if (chooseShip && ((uint)target >= (uint)checkpoint.player.ships.Length
                || checkpoint.player.ships[target].destroyed)) continue;
            if (catalog.TryAdvance(definition, run.runBuffs, seed, checkpoint.player.ships.Length == 2,
                run.currentLevelIndex, run.currentLevelIndex, out var draft, out _, target))
                eligible.Add(draft);
        }
        reason = "No eligible enhancement is available.";
        if (eligible.Count == 0) return false;
        var updated = eligible[Next(eligible.Count)];
        var next = GetModifiers(updated);
        checkpoint.player.ScaleAbilityRecovery(modifiers.AbilityCooldown, next.AbilityCooldown);
        foreach (var ship in checkpoint.player.ships)
            ship.ApplyBetweenBattleBuffs(updated, modifiers, next);
        modifiers = next;
        run.runBuffs = updated;
        reason = null;
        return true;
    }

    private RunBuffModifiers GetModifiers(RunBuffState state)
    {
        var result = RunBuffModifiers.Identity;
        if (state?.buffs != null)
            foreach (var progress in state.buffs)
                if (catalog.TryGet(progress.id, out var definition)) definition.Accumulate(progress, ref result);
        return result;
    }
}
