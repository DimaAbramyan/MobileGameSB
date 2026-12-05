using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class RunBuffDebugWindow : EditorWindow
{
    private string message;
    private Vector2 scroll;
    private GameObject selectionHost;
    [MenuItem("Tools/Infinite/Run Buffs")]
    public static void Open() => GetWindow<RunBuffDebugWindow>("Infinity Run Buffs");
    private void OnInspectorUpdate() => Repaint();
    private void OnGUI()
    {
        if (!Application.isPlaying)
        { EditorGUILayout.HelpBox("Запустите забег Infinity в Play Mode.", MessageType.Info); return; }
        var context = ProjectContext.Instance;
        var manager = context != null ? context.Container.TryResolve<RunBuffManager>() : null;
        if (manager == null || !manager.IsActive)
        { EditorGUILayout.HelpBox("Активный забег Infinity не найден.", MessageType.Info); return; }
        EditorGUILayout.LabelField("Заряды возрождения", manager.RevivalCharges.ToString());
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var definition in manager.GetAvailableBuffs())
        {
            if (!manager.CanOffer(definition)) continue;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(definition.DisplayName, "Уровень: " + manager.GetLevel(definition.Id));
            EditorGUILayout.LabelField(definition.ShipTargetDescription?.GetLocalizedString()
                ?? definition.OfferDescription(manager.GetLevel(definition.Id)), EditorStyles.wordWrappedLabel);
            using (new EditorGUI.DisabledScope(selectionHost != null))
                if (GUILayout.Button("Выдать: " + definition.Id))
                {
                    if (definition.ShipTargetDescription == null)
                        message = manager.TryGrant(definition.Id, out string reason) ? "Бафф выдан." : reason;
                    else
                        SelectShip(context.Container, manager, definition);
                }
        }
        EditorGUILayout.EndScrollView();
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Изменения попадут в следующий Wave Checkpoint. Прерывание волны откатывает её состояние по обычным правилам забега.", MessageType.Info);
    }

    private void SelectShip(DiContainer container, RunBuffManager manager, RunBuffDefinition definition)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<ShipSelection>("Assets/Prefub/UI/ShipSelection.prefab");
        var player = FindFirstObjectByType<PlayerController>();
        if (prefab == null || player == null) return;
        selectionHost = new GameObject("Ship selection test", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = selectionHost.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        var scaler = selectionHost.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(720, 1280);
        var team = player.GetShipSelectionTeam(container.TryResolve<ContentCatalogService>(),
            container.TryResolve<TeamSave>()?.AllSavesThatLoaded);
        manager.SelectShipAndGrant(definition.Id, prefab, selectionHost.transform, team, (_, granted) =>
        {
            if (selectionHost != null) Destroy(selectionHost);
            selectionHost = null;
            message = granted ? definition.DisplayName : string.Empty;
        });
    }

    private void OnDisable()
    {
        if (selectionHost != null) Destroy(selectionHost);
    }
}

[CustomPropertyDrawer(typeof(RunBuffCatalog))]
public sealed class RunBuffCatalogDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => EditorGUI.GetPropertyHeight(property.FindPropertyRelative("definitions"), true) + EditorGUIUtility.singleLineHeight + 4;
    public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label)
    {
        var list = property.FindPropertyRelative("definitions");
        float height = EditorGUI.GetPropertyHeight(list, true);
        EditorGUI.PropertyField(new Rect(rect.x, rect.y, rect.width, height), list, label, true);
        if (!GUI.Button(new Rect(rect.x, rect.y + height + 4, rect.width, EditorGUIUtility.singleLineHeight), "Add Run Buff definition…")) return;
        var menu = new GenericMenu();
        var owner = property.serializedObject;
        string path = list.propertyPath;
        foreach (var type in TypeCache.GetTypesDerivedFrom<RunBuffDefinition>())
        {
            if (type.IsAbstract || !type.IsSerializable || type.GetConstructor(Type.EmptyTypes) == null) continue;
            var selected = type;
            menu.AddItem(new GUIContent(type.Name), false, () =>
            {
                owner.Update();
                var entries = owner.FindProperty(path);
                entries.arraySize++;
                entries.GetArrayElementAtIndex(entries.arraySize - 1).managedReferenceValue = Activator.CreateInstance(selected);
                owner.ApplyModifiedProperties();
            });
        }
        menu.ShowAsContext();
    }
}
