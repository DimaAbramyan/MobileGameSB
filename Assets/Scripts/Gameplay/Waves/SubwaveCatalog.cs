using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Waves/Subwave Catalog", fileName = "SubwaveCatalog")]
public sealed class SubwaveCatalog : ScriptableObject
{
    [SerializeField] private List<SubwaveDefinition> entries = new();
    public IReadOnlyList<SubwaveDefinition> Entries => entries;
    public void Add(SubwaveDefinition definition) => entries.Add(definition);
    public void Remove(SubwaveDefinition definition) => entries.Remove(definition);
    public List<string> ValidateIdentity()
    {
        var errors = new List<string>();
        if (entries == null) { errors.Add("Catalog entry collection is missing."); return errors; }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in entries)
        {
            if (d == null) { errors.Add("Catalog contains a missing entry."); continue; }
            if (string.IsNullOrWhiteSpace(d.ContentId) || !ids.Add(d.ContentId)) errors.Add("Catalog: empty/duplicate ContentId: " + d.ContentId);
        }
        return errors;
    }
}
