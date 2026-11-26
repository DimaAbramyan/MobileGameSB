using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(ShipPixelTrailController))]
public sealed class ShipPixelTrailControllerEditor : Editor
{
    private ReorderableList list;
    private SerializedProperty mounts;
    private int selected;

    private void OnEnable()
    {
        mounts = serializedObject.FindProperty("mounts");
        list = new ReorderableList(serializedObject, mounts, true, true, true, true);
        list.drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Engine Mounts — Enabled / Name / Intensity");
        list.drawElementCallback = (rect, index, active, focused) =>
        {
            var entry = mounts.GetArrayElementAtIndex(index);
            rect.y += 2; rect.height = EditorGUIUtility.singleLineHeight;
            EditorGUI.PropertyField(new Rect(rect.x, rect.y, 20, rect.height), entry.FindPropertyRelative("emissionEnabled"), GUIContent.none);
            EditorGUI.PropertyField(new Rect(rect.x + 24, rect.y, rect.width - 105, rect.height), entry.FindPropertyRelative("engineId"), GUIContent.none);
            EditorGUI.PropertyField(new Rect(rect.xMax - 75, rect.y, 75, rect.height), entry.FindPropertyRelative("intensityMultiplier"), GUIContent.none);
        };
        list.onSelectCallback = value => { selected = value.index; SceneView.RepaintAll(); };
        list.onAddCallback = value =>
        {
            serializedObject.ApplyModifiedProperties();
            selected = AddMount((ShipPixelTrailController)target, "Engine " + (mounts.arraySize + 1), Vector3.zero);
            serializedObject.Update(); value.index = selected; SceneView.RepaintAll();
        };
        list.onRemoveCallback = value =>
        {
            serializedObject.ApplyModifiedProperties();
            RemoveMount((ShipPixelTrailController)target, value.index);
            serializedObject.Update(); selected = Mathf.Max(0, value.index - 1); value.index = selected;
            SceneView.RepaintAll();
        };
    }

    public override void OnInspectorGUI()
    {
        var controller = (ShipPixelTrailController)target;
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("owner"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("host"));
        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("globalTrailSettings"), new GUIContent("Global Trail Settings"), true);
        EditorGUILayout.Space();
        bool asset = EditorUtility.IsPersistent(controller);
        if (asset)
        {
            EditorGUILayout.HelpBox("Open the prefab to add points or edit their positions in Scene View.", MessageType.Info);
            if (GUILayout.Button("Open Prefab")) AssetDatabase.OpenAsset(controller.gameObject);
        }
        using (new EditorGUI.DisabledScope(Application.isPlaying || asset)) list.DoLayoutList();
        selected = Mathf.Clamp(selected, 0, Mathf.Max(0, mounts.arraySize - 1));
        if (mounts.arraySize > 0)
        {
            var entry = mounts.GetArrayElementAtIndex(selected);
            EditorGUILayout.LabelField("Selected Engine", EditorStyles.boldLabel);
            Draw(entry, "engineId", "Name / ID");
            Draw(entry, "point");
            Draw(entry, "emissionEnabled");
            Draw(entry, "profile");
            Draw(entry, "intensityMultiplier");
            Draw(entry, "overrideDirection", "Override Profile Direction");
            if (entry.FindPropertyRelative("overrideDirection").boolValue)
            {
                Draw(entry, "emissionDirection", "Local Emission Direction");
                if (entry.FindPropertyRelative("emissionDirection").vector2Value.sqrMagnitude < .000001f)
                    EditorGUILayout.HelpBox("Direction is zero: directional particle motion is disabled.", MessageType.Warning);
            }
            var point = entry.FindPropertyRelative("point").objectReferenceValue as Transform;
            if (point != null)
            {
                using (new EditorGUI.DisabledScope(asset || Application.isPlaying || !point.IsChildOf(controller.transform)))
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 position = EditorGUILayout.Vector3Field("Point Local Position", point.localPosition);
                    float angle = EditorGUILayout.FloatField("Point Local Rotation Z", point.localEulerAngles.z);
                    if (EditorGUI.EndChangeCheck()) SetMountPose(point, position, Quaternion.Euler(point.localEulerAngles.x, point.localEulerAngles.y, angle));
                }
            }
            Draw(entry, "seedOffset");
            Draw(entry, "speedAffectsEmission");
            if (entry.FindPropertyRelative("speedAffectsEmission").boolValue)
            {
                Draw(entry, "referenceSpeed"); Draw(entry, "minimumEmissionMultiplier"); Draw(entry, "emissionOverSpeed");
            }
        }
        bool changed = serializedObject.ApplyModifiedProperties();
        if (changed)
        {
            SceneView.RepaintAll();
            if (Application.isPlaying) controller.RefreshTrailSettings();
        }
        if (controller.Mounts.Length == 0) EditorGUILayout.HelpBox("Add an engine and position its point at any nozzle location.", MessageType.Info);
        for (int i = 0; i < controller.Mounts.Length; i++)
        {
            var mount = controller.Mounts[i];
            if (mount == null || mount.point == null || !mount.point.IsChildOf(controller.transform) || mount.point == controller.transform || mount.profile == null)
                EditorGUILayout.HelpBox($"Engine {i + 1}: assign a child point and a valid default profile.", MessageType.Warning);
            for (int j = 0; j < i; j++)
                if (mount?.point != null && mount.point == controller.Mounts[j]?.point)
                    EditorGUILayout.HelpBox($"Engine {i + 1}: this point is already used by another engine.", MessageType.Warning);
        }
        PixelTrailLivePreview.DrawInspector(controller);
        EditorGUILayout.HelpBox("Click an engine in Scene View, then drag its position or Z rotation handle. Minus removes the mount entry; its Transform is kept. Compatible engines share one Mesh. Player saves contain only style and color.", MessageType.None);
    }

    private static void Draw(SerializedProperty entry, string field, string label = null)
    {
        var property = entry.FindPropertyRelative(field);
        if (label == null) EditorGUILayout.PropertyField(property, true);
        else EditorGUILayout.PropertyField(property, new GUIContent(label), true);
    }

    public static int AddMount(ShipPixelTrailController controller, string name, Vector3 localPosition)
    {
        if (EditorUtility.IsPersistent(controller)) throw new System.InvalidOperationException("Open the prefab before adding engine points.");
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Add Engine Mount");
        var root = controller.transform.Find("TrailMounts");
        if (root == null)
        {
            var container = new GameObject("TrailMounts"); Undo.RegisterCreatedObjectUndo(container, "Add trail group");
            container.transform.SetParent(controller.transform, false); root = container.transform;
        }
        var point = new GameObject(name); Undo.RegisterCreatedObjectUndo(point, "Add engine point");
        point.transform.SetParent(root, false); point.transform.localPosition = localPosition;
        var data = new SerializedObject(controller); data.Update();
        var array = data.FindProperty("mounts"); int index = array.arraySize++;
        var entry = array.GetArrayElementAtIndex(index);
        entry.FindPropertyRelative("engineId").stringValue = name;
        entry.FindPropertyRelative("point").objectReferenceValue = point.transform;
        entry.FindPropertyRelative("profile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PixelTrailProfile>("Assets/Config/PixelTrails/PixelTrailShipDefault.asset");
        entry.FindPropertyRelative("emissionEnabled").boolValue = true;
        entry.FindPropertyRelative("intensityMultiplier").floatValue = 1;
        entry.FindPropertyRelative("overrideDirection").boolValue = false;
        entry.FindPropertyRelative("emissionDirection").vector2Value = Vector2.down;
        entry.FindPropertyRelative("speedAffectsEmission").boolValue = false;
        entry.FindPropertyRelative("referenceSpeed").floatValue = 5;
        entry.FindPropertyRelative("minimumEmissionMultiplier").floatValue = .1f;
        entry.FindPropertyRelative("emissionOverSpeed").animationCurveValue = AnimationCurve.Linear(0, 1, 1, 1.8f);
        entry.FindPropertyRelative("seedOffset").intValue = (index + 1) * 104729;
        data.ApplyModifiedProperties(); MarkChanged(controller); Undo.CollapseUndoOperations(group);
        return index;
    }

    public static void RemoveMount(ShipPixelTrailController controller, int index)
    {
        var data = new SerializedObject(controller); data.Update(); var array = data.FindProperty("mounts");
        if (index < 0 || index >= array.arraySize) return;
        array.DeleteArrayElementAtIndex(index); data.ApplyModifiedProperties(); MarkChanged(controller);
    }

    // Shared by Inspector fields, Scene handles and authoring verification.
    public static void SetMountPose(Transform point, Vector3 localPosition, Quaternion localRotation)
    {
        Undo.RecordObject(point, "Move Engine Mount");
        point.SetLocalPositionAndRotation(localPosition, localRotation);
        MarkChanged(point);
    }

    private static void MarkChanged(Object value)
    {
        EditorUtility.SetDirty(value);
        if (PrefabUtility.IsPartOfPrefabInstance(value)) PrefabUtility.RecordPrefabInstancePropertyModifications(value);
        var component = value as Component;
        if (component != null && component.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
    }

    private void OnSceneGUI()
    {
        var controller = (ShipPixelTrailController)target;
        for (int i = 0; i < controller.Mounts.Length; i++)
        {
            var mount = controller.Mounts[i]; if (mount?.point == null) continue;
            DrawMarker(mount, i == selected);
            float size = HandleUtility.GetHandleSize(mount.point.position) * .045f;
            if (Handles.Button(mount.point.position, Quaternion.identity, size, size * 1.5f, Handles.DotHandleCap))
            { selected = i; list.index = i; Repaint(); }
        }
        if (selected >= controller.Mounts.Length || Application.isPlaying) return;
        var point = controller.Mounts[selected]?.point;
        if (point == null || point == controller.transform || !point.IsChildOf(controller.transform)) return;
        EditorGUI.BeginChangeCheck();
        Vector3 position = Handles.PositionHandle(point.position, Tools.pivotRotation == PivotRotation.Local ? point.rotation : Quaternion.identity);
        Quaternion rotation = Handles.Disc(point.rotation, point.position, Vector3.forward, HandleUtility.GetHandleSize(point.position) * .35f, false, 15);
        if (EditorGUI.EndChangeCheck())
        {
            Vector3 local = point.parent != null ? point.parent.InverseTransformPoint(position) : position;
            Quaternion localRotation = point.parent != null ? Quaternion.Inverse(point.parent.rotation) * rotation : rotation;
            SetMountPose(point, local, localRotation);
        }
    }

    private static void DrawMarker(ShipPixelTrailMount mount, bool active)
    {
        Vector3 direction = PixelTrailEmitter.ResolveDirection(mount.profile, mount.point.rotation, mount.overrideDirection, mount.emissionDirection);
        Handles.color = !mount.emissionEnabled || mount.intensityMultiplier <= 0 ? Color.gray : active ? Color.yellow : Color.cyan;
        float size = HandleUtility.GetHandleSize(mount.point.position) * .22f;
        Handles.DrawWireDisc(mount.point.position, Vector3.forward, size * .18f);
        if (direction.sqrMagnitude > .0001f)
            Handles.ArrowHandleCap(0, mount.point.position, Quaternion.LookRotation(direction, Vector3.forward), size, EventType.Repaint);
        string text = mount.DisplayName + " ×" + mount.intensityMultiplier.ToString("0.##");
        float localX = mount.point.localPosition.x;
        float side = Mathf.Abs(localX) < .0001f ? 0 : Mathf.Sign(localX);
        Vector3 labelWorld = mount.point.position + Vector3.up * size * (active ? .7f : -.65f)
            + Vector3.right * side * size * .35f;
        Handles.BeginGUI();
        Vector2 labelPosition = HandleUtility.WorldToGUIPoint(labelWorld);
        var content = new GUIContent(text);
        Vector2 labelSize = EditorStyles.whiteMiniLabel.CalcSize(content);
        float anchor = side < 0 ? labelSize.x : side > 0 ? 0 : labelSize.x * .5f;
        GUI.Label(new Rect(labelPosition.x - anchor, labelPosition.y, labelSize.x, labelSize.y), content, EditorStyles.whiteMiniLabel);
        Handles.EndGUI();
    }

    [DrawGizmo(GizmoType.NonSelected | GizmoType.InSelectionHierarchy)]
    private static void DrawMountGizmos(ShipPixelTrailController controller, GizmoType type)
    {
        foreach (var mount in controller.Mounts)
        {
            if (mount?.point == null) continue;
            Gizmos.color = mount.emissionEnabled ? Color.cyan : Color.gray;
            Vector3 direction = PixelTrailEmitter.ResolveDirection(mount.profile, mount.point.rotation, mount.overrideDirection, mount.emissionDirection).normalized;
            float size = HandleUtility.GetHandleSize(mount.point.position) * .16f;
            Gizmos.DrawWireSphere(mount.point.position, size * .12f);
            Gizmos.DrawLine(mount.point.position, mount.point.position + direction * size);
        }
    }
}
