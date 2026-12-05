using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Waves/Difficulty Curve Catalog")]
public sealed class WaveDifficultyCurveCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        [SerializeField] private string id = "";
        [SerializeField] private string displayName = "";
        [SerializeField] private AnimationCurve curve = AnimationCurve.Linear(0, 0, 1, 0);
        [SerializeField, Min(0f)] private float selectionWeight = 1f;

        public string Id => id;
        public string DisplayName => displayName;
        public AnimationCurve Curve => curve;
        public float SelectionWeight => selectionWeight;
    }

    [SerializeField] private List<Entry> entries = new();
    [SerializeField, Min(0f)] private float curveAmplitudeFactor = .1f;
    [SerializeField, Min(0f)] private float minimumCurveAmplitude = 1f;
    [SerializeField, Min(0f), Tooltip("Full width of the random deviation range around each wave's budget.")]
    private float budgetSpread = 2f;

    public IReadOnlyList<Entry> Entries => entries;
    public float CurveAmplitudeFactor => curveAmplitudeFactor;
    public float MinimumCurveAmplitude => minimumCurveAmplitude;
    public float BudgetSpread => budgetSpread;
}
