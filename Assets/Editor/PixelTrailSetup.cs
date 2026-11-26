using UnityEditor;
using UnityEngine;

public static class PixelTrailSetup
{
    public const string Folder = "Assets/Config/PixelTrails";
    public const string RigPath = Folder + "/PixelTrailRig.prefab";

    [MenuItem("Tools/Pixel Trails/Create Prototype Assets")]
    public static void CreateAssets()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Config", "PixelTrails");
        string materialPath = Folder + "/PixelTrail.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Game/Pixel Trail"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        string profilePath = Folder + "/PixelTrailDefault.asset";
        var profile = AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(profilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<PixelTrailProfile>();
            profile.material = material;
            AssetDatabase.CreateAsset(profile, profilePath);
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(RigPath) == null)
        {
            var rig = new GameObject("Pixel Trail Rig");
            var system = rig.AddComponent<PixelTrailSystem>();
            var serialized = new SerializedObject(system);
            serialized.FindProperty("profile").objectReferenceValue = profile;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var nozzle = new GameObject("Engine Emitter");
            nozzle.transform.SetParent(rig.transform, false);
            nozzle.transform.localPosition = new Vector3(0f, -0.3f, 0f);
            nozzle.AddComponent<PixelTrailEmitter>().system = system;
            PrefabUtility.SaveAsPrefabAsset(rig, RigPath);
            Object.DestroyImmediate(rig);
        }
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Pixel Trails/Attach To Selected Ship")]
    public static void Attach()
    {
        var target = Selection.activeGameObject;
        var ship = target != null ? target.GetComponentInParent<ParentShip>() : null;
        if (ship == null) { Debug.LogError("Select a ParentShip in a scene or Prefab Mode."); return; }
        if (ship.GetComponentInChildren<PixelTrailSystem>(true) != null)
        { Debug.LogWarning("This ship already has a pixel trail rig.", ship); return; }
        CreateAssets();
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RigPath), ship.transform);
        Undo.RegisterCreatedObjectUndo(rig, "Attach pixel trail");
        foreach (var emitter in rig.GetComponentsInChildren<PixelTrailEmitter>(true))
        {
            Undo.RecordObject(emitter, "Assign trail owner");
            emitter.owner = ship;
            PrefabUtility.RecordPrefabInstancePropertyModifications(emitter);
            EditorUtility.SetDirty(emitter);
        }
        Selection.activeGameObject = rig;
        EditorUtility.SetDirty(ship);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(ship.gameObject.scene);
    }

    [MenuItem("Tools/Pixel Trails/Create Motion Demo Profile")]
    public static void CreateMotionProfile()
    {
        CreateAssets();
        string path = Folder + "/PixelTrailMotionDemo.asset";
        if (AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(path) != null) return;
        var profile = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(Folder + "/PixelTrailDefault.asset"));
        profile.name = "PixelTrailMotionDemo";
        profile.lifetime = 1.2f;
        profile.motionMode = PixelTrailMotionMode.Directional | PixelTrailMotionMode.RandomDrift | PixelTrailMotionMode.Turbulence;
        profile.direction = Vector2.down;
        profile.speed = 1.7f;
        profile.speedOverLifetime = AnimationCurve.Linear(0f, 1f, 1f, .55f);
        profile.randomSpeedMin = .05f;
        profile.randomSpeedMax = .3f;
        profile.turbulenceStrength = .28f;
        profile.turbulenceFrequency = 1.2f;
        profile.turbulenceSpeed = .65f;
        AssetDatabase.CreateAsset(profile, path);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Pixel Trails/Create Stage 3 Profiles")]
    public static void CreateStage3Profiles()
    {
        CreateMotionProfile();
        string[] names = { "PixelTrailDense", "PixelTrailExpanding", "PixelTrailSparse" };
        for (int i = 0; i < names.Length; i++)
        {
            string path = Folder + "/" + names[i] + ".asset";
            if (AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(path) != null) continue;
            var p = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(Folder + "/PixelTrailMotionDemo.asset"));
            p.name = names[i];
            p.emissionMode = PixelTrailEmissionMode.Hybrid;
            p.emissionRate = i == 0 ? 1100 : i == 1 ? 650 : 320;
            p.emissionSpacing = .01f;
            p.widthMode = PixelTrailWidthMode.OverLifetime;
            p.width = i == 2 ? 5 : 3;
            p.maxWidth = i == 0 ? 9 : 22;
            p.widthOverLifetime = new AnimationCurve(new Keyframe(0, 1f / p.width),
                new Keyframe(.55f, i == 0 ? 2.5f : i == 1 ? 5f : 2.5f),
                new Keyframe(1, i == 0 ? 2f : i == 1 ? 7f : 3f));
            p.widthDistribution = i == 0 ? PixelTrailWidthDistribution.CenterWeighted : PixelTrailWidthDistribution.Uniform;
            p.densityMode = PixelTrailDensityMode.OverLifetime;
            p.emissionDensity = i == 2 ? .55f : 1f;
            p.densityOverLifetime = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.2f, 1),
                new Keyframe(.65f, i == 2 ? .4f : .85f), new Keyframe(1, i == 2 ? .1f : .45f));
            p.randomSpeedMin = 0f;
            p.randomSpeedMax = i == 0 ? .04f : i == 1 ? .12f : .4f;
            p.turbulenceStrength = i == 0 ? .04f : i == 1 ? .2f : .4f;
            AssetDatabase.CreateAsset(p, path);
        }
        AssetDatabase.SaveAssets();
    }
}
