using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// Read-only guard: never saves/discards pre-existing user changes or opens a dialog.
public static class InfiniteTestPreflight
{
    public static object Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Tests require idle, compiled Edit Mode.");
        var dirty = new List<string>();
        var scenes = new List<string>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            scenes.Add(scene.path);
            if (scene.isDirty) dirty.Add(string.IsNullOrEmpty(scene.path) ? scene.name + " (unsaved scene)" : scene.path);
        }
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.scene.isDirty) dirty.Add(stage.assetPath + " (Prefab Stage)");
        string[] targets = { "Assets/Resources/ProjectContext.prefab", "Assets/Config/Infinite/InfiniteMode.asset",
            "Assets/Config/Infinite/InfiniteWaveCatalog.asset", "Assets/Config/Infinite/PrototypeDifficulty.asset",
            "Assets/Config/Infinite/Normal.asset", "Assets/Config/Infinite/Hard.asset", "Assets/Config/Infinite/Nightmare.asset", "Assets/Prefub/UI/InfinitePreparation.prefab" };
        foreach (string path in targets)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset != null && EditorUtility.IsDirty(asset)) dirty.Add(path);
        }
        if (dirty.Count != 0)
            throw new InvalidOperationException("Tests stopped before scene switching. Unsaved user changes: " + string.Join(", ", dirty));
        return new { ready = true, scenes, dirtyCount = 0 };
    }
}
