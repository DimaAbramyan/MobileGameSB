using System;
using UnityEngine;
using UnityEngine.Localization;

[CreateAssetMenu(menuName = "Game/Infinite/Event")]
public sealed class InfiniteEventDefinition : ScriptableObject
{
    public string id;
    [Min(0), Tooltip("Maximum encounters per run. Zero means unlimited.")]
    public int maxOccurrencesPerRun = 1;
    public string initialStageId;
    public LocalizedString title = new();
    public InfiniteEventStage[] stages = Array.Empty<InfiniteEventStage>();

    public InfiniteEventStage FindStage(string stageId) =>
        stages == null ? null : Array.Find(stages, stage => stage != null && stage.id == stageId);

    internal bool IsValid()
    {
        if (maxOccurrencesPerRun < 0 || string.IsNullOrWhiteSpace(id) || stages == null || string.IsNullOrWhiteSpace(initialStageId)
            || FindStage(initialStageId) == null) return false;
        var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in stages)
        {
            if (stage == null || string.IsNullOrWhiteSpace(stage.id) || !ids.Add(stage.id)
                || stage.description == null || stage.description.IsEmpty || stage.choices == null || stage.choices.Length == 0)
                return false;
            foreach (var choice in stage.choices)
                if (choice == null || choice.label == null || choice.label.IsEmpty
                    || !choice.CompletesEvent && FindStage(choice.nextStageId) == null
                    || choice.consequences == null || Array.Exists(choice.consequences, effect => effect == null))
                    return false;
        }
        return true;
    }
}

[Serializable]
public sealed class InfiniteEventStage
{
    public string id;
    public Sprite image;
    public LocalizedString description = new();
    public InfiniteEventChoice[] choices = Array.Empty<InfiniteEventChoice>();
}

[Serializable]
public sealed class InfiniteEventChoice
{
    public LocalizedString label = new();
    [Tooltip("Leave empty to complete the event.")]
    public string nextStageId;
    [SerializeReference] public InfiniteEventConsequence[] consequences = Array.Empty<InfiniteEventConsequence>();
    public bool CompletesEvent => string.IsNullOrWhiteSpace(nextStageId);

    internal LocalizedString GetShipTarget(RunBuffCatalog catalog, out Func<ShipSelectionCandidate, bool> eligible)
    {
        var effects = new System.Collections.Generic.List<InfiniteEventConsequence>();
        LocalizedString description = null;
        foreach (var effect in consequences)
        {
            var text = effect.ShipTargetDescription(catalog);
            if (text == null) continue;
            effects.Add(effect);
            description ??= text;
        }
        eligible = member => effects.TrueForAll(effect => effect.CanTarget(member.Ship, catalog));
        return effects.Count > 1 ? ShipSelection.Text("eventEffects") : description;
    }
}
