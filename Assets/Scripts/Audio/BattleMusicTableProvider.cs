using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

// Uses Unity Localization's documented ITableProvider extension; all other tables keep their current provider.
public sealed class BattleMusicTableProvider : ITableProvider, IDisposable
{
    public const string TableName = "BattleAudio";
    private readonly BattleMusicCatalog catalog;
    private readonly ITableProvider previous;
    private readonly SharedTableData shared;
    private readonly Dictionary<string, StringTable> tables = new();
    public BattleMusicTableProvider(BattleMusicCatalog catalog)
    {
        this.catalog = catalog;
        previous = LocalizationSettings.StringDatabase.TableProvider;
        shared = ScriptableObject.CreateInstance<SharedTableData>(); shared.TableCollectionName = TableName;
        LocalizationSettings.StringDatabase.TableProvider = this;
    }
    public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string name, Locale locale) where TTable : LocalizationTable
    {
        if (typeof(TTable) != typeof(StringTable) || name != TableName)
            return previous?.ProvideTableAsync<TTable>(name, locale) ?? default;
        string code = locale.Identifier.Code;
        if (!tables.TryGetValue(code, out var table))
        {
            BattleMusicCatalog.Translation translation = null, english = null;
            foreach (var entry in catalog.translations)
            { if (entry.code == code) translation = entry; if (entry.code == "en") english = entry; }
            translation ??= english;
            if (translation == null) throw new InvalidOperationException("Battle music catalog has no translation for " + code);
            table = ScriptableObject.CreateInstance<StringTable>(); table.SharedData = shared; table.LocaleIdentifier = locale.Identifier;
            table.AddEntry("audio.battle_music", translation.title); table.AddEntry("audio.music_credits", translation.credits);
            table.AddEntry("audio.music_unavailable", translation.unavailable); tables.Add(code, table);
        }
        return Addressables.ResourceManager.CreateCompletedOperation(table as TTable, null);
    }
    public void Dispose()
    {
        if (ReferenceEquals(LocalizationSettings.StringDatabase.TableProvider, this)) LocalizationSettings.StringDatabase.TableProvider = previous;
        foreach (var entry in tables)
        {
            var locale = LocalizationSettings.AvailableLocales.GetLocale(entry.Key);
            if (locale != null) LocalizationSettings.StringDatabase.ReleaseTable(TableName, locale);
            ReleaseObject(entry.Value);
        }
        tables.Clear(); ReleaseObject(shared);
    }
    private static void ReleaseObject(UnityEngine.Object value)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(value);
        else UnityEngine.Object.DestroyImmediate(value);
    }
}
