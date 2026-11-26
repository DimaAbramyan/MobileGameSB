using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(EnemyLaserGeometry))]
public sealed class EnemyLaserGeometryDrawer : PropertyDrawer
{
    public static IEnumerable<string> Fields(SerializedProperty p)
    {
        yield return "#Geometry";
        yield return "lengthMode";
        if (p.FindPropertyRelative("lengthMode").intValue == (int)EnemyLaserLengthMode.Custom) yield return "laserLength";
        else yield return "lengthOffset";
        yield return "laserWidth"; yield return "laserOffset";
        yield return "#Size Behaviour";
        yield return "constantWidth";
        if (!p.FindPropertyRelative("constantWidth").boolValue) yield return "widthCurve";
        yield return "constantLength";
        if (!p.FindPropertyRelative("constantLength").boolValue) yield return "lengthCurve";
    }
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EnemyLaserSettingsDrawer.Height(property, Fields(property));
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        => EnemyLaserSettingsDrawer.Draw(position, property, Fields(property));
}

[CustomPropertyDrawer(typeof(EnemyLaserSettings))]
public sealed class EnemyLaserSettingsDrawer : PropertyDrawer
{
    public static IEnumerable<string> Fields(SerializedProperty p)
    {
        yield return "autoLengthForBounces";
        yield return "geometry";
        yield return "activitySequence";
        yield return "#Duration";
        yield return "laserDuration"; yield return "completeFullRotationBeforeEndingAttack"; yield return "activationDelay";
        yield return "fadeInDuration"; yield return "fadeOutDuration";
        yield return "followLayoutRotation"; yield return "followOrigin"; yield return "surviveSourceDestruction";
        yield return "#Damage";
        yield return "damage"; yield return "damageMode";
        if (p.FindPropertyRelative("damageMode").intValue == (int)EnemyLaserDamageMode.Periodic) yield return "damageInterval";
        yield return "#Telegraph"; yield return "enableTelegraph";
        if (!p.FindPropertyRelative("enableTelegraph").boolValue) yield break;
        yield return "predictionMode"; yield return "telegraphDuration";
        if (p.FindPropertyRelative("predictionMode").intValue == (int)EnemyLaserPredictionMode.FutureState)
        { yield return "predictionOffset"; yield return "showDuringInactivePhases"; }
        else if (p.FindPropertyRelative("predictionMode").intValue == (int)EnemyLaserPredictionMode.FullAnimation)
        { yield return "animationSpeedMultiplier"; yield return "holdAfterAnimation"; } yield return "telegraphColor"; yield return "telegraphOpacity";
        yield return "telegraphFadeIn"; yield return "telegraphFadeOut";
        if (p.FindPropertyRelative("predictionMode").intValue == (int)EnemyLaserPredictionMode.FullAnimation)
        {
            yield return "overrideTelegraphGeometry";
            if (p.FindPropertyRelative("overrideTelegraphGeometry").boolValue) yield return "telegraphGeometry";
        }
    }
    internal static float Height(SerializedProperty p, IEnumerable<string> fields) =>
        WaveInspectorSections.Height(p, fields, field => EditorGUI.GetPropertyHeight(p.FindPropertyRelative(field), true));

    internal static void Draw(Rect position, SerializedProperty p, IEnumerable<string> fields)
    {
        EditorGUI.BeginProperty(position, GUIContent.none, p);
        WaveInspectorSections.Draw(ref position, p, fields,
            field => EditorGUI.GetPropertyHeight(p.FindPropertyRelative(field), true),
            (rect, field) =>
            {
                EditorGUI.BeginChangeCheck();
                EditorGUI.PropertyField(rect, p.FindPropertyRelative(field), true);
                if (EditorGUI.EndChangeCheck() && field == "holdAfterAnimation")
                    p.FindPropertyRelative("legacyTelegraphTiming").boolValue = false;
            });
        EditorGUI.EndProperty();
    }
    private static string RotationWarning(SerializedProperty laser)
    {
        if (!laser.FindPropertyRelative("completeFullRotationBeforeEndingAttack").boolValue) return null;
        if (laser.FindPropertyRelative("activitySequence.enableActivitySequence").boolValue)
            return "Activity Sequence determines the complete attack duration and takes priority over Complete Full Rotation. Rotation keeps its configured speed and angle limits; Reset/Pause occurs after the last phase.";
        string path = laser.propertyPath;
        int dot = path.LastIndexOf('.');
        var shooting = dot < 0 ? null : laser.serializedObject.FindProperty(path.Substring(0, dot));
        var rotation = shooting?.FindPropertyRelative("rotation");
        if (!laser.FindPropertyRelative("followLayoutRotation").boolValue || rotation == null
            || shooting.FindPropertyRelative("layoutRotationEnabled")?.boolValue != true
            || rotation.FindPropertyRelative("rotationMode").intValue != (int)FourWayEnemyRotationMode.ByAngle
            || !float.IsFinite(rotation.FindPropertyRelative("rotationAngle").floatValue)
            || Mathf.Approximately(rotation.FindPropertyRelative("rotationAngle").floatValue, 0f)
            || !float.IsFinite(rotation.FindPropertyRelative("rotationSpeedDegreesPerSecond").floatValue)
            || rotation.FindPropertyRelative("rotationSpeedDegreesPerSecond").floatValue <= 0f)
            return "Complete Full Rotation requires Follow Layout Rotation and enabled By Angle rotation with a finite non-zero angle and positive speed. Otherwise Laser Duration is used.";
        if (rotation.FindPropertyRelative("onAttackFinished").intValue != (int)EnemyLayoutRotationOnAttackFinished.ResetRotation)
            return "Finite rotation keeps its progress with Continue/Pause. Repeated sweeps need Reset Rotation or an explicit restart. If the angle is already reached, Laser Duration is used instead of an empty attack.";
        return null;
    }
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => Height(property, Fields(property)) + (RotationWarning(property) == null ? 0f : 62f);
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        string warning = RotationWarning(property);
        var fieldsRect = position;
        if (warning != null) fieldsRect.height -= 62f;
        Draw(fieldsRect, property, Fields(property));
        if (warning != null) EditorGUI.HelpBox(new Rect(position.x, fieldsRect.yMax + 2f, position.width, 60f), warning, MessageType.Warning);
    }
}

[CustomPropertyDrawer(typeof(EnemyLaserActivitySequence))]
public sealed class EnemyLaserActivitySequenceDrawer : PropertyDrawer
{
    private static float Line => EditorGUIUtility.singleLineHeight;
    private static float Row => Line * 2f + 10f;
    public override float GetPropertyHeight(SerializedProperty p, GUIContent label)
    {
        float height = Line * 2f + 8f;
        if (!p.FindPropertyRelative("enableActivitySequence").boolValue) return height;
        int count = p.FindPropertyRelative("phases").arraySize;
        return height + (Line + 3f) * 2f + count * Row + Line * 2f + 14f + (count == 0 ? 38f : 0f);
    }
    public override void OnGUI(Rect rect, SerializedProperty p, GUIContent label)
    {
        EditorGUI.BeginProperty(rect, label, p);
        rect.height = Line;
        EditorGUI.LabelField(rect, "Activity Sequence", EditorStyles.boldLabel);
        rect.y += Line + 3f;
        var enabled = p.FindPropertyRelative("enableActivitySequence");
        EditorGUI.PropertyField(rect, enabled, new GUIContent("Enable Activity Sequence"));
        if (!enabled.boolValue) { EditorGUI.EndProperty(); return; }
        rect.y += Line + 5f;
        EditorGUI.PropertyField(rect, p.FindPropertyRelative("repeatUntilLaserDuration"), new GUIContent("Repeat Until Laser Duration"));
        rect.y += Line + 3f;
        EditorGUI.PropertyField(rect, p.FindPropertyRelative("pauseRotationDuringInactivePhases"), new GUIContent("Pause Rotation During OFF"));
        rect.y += Line + 3f;
        var phases = p.FindPropertyRelative("phases");
        int move = -1, destination = -1, remove = -1;
        for (int i = 0; i < phases.arraySize; i++)
        {
            var phase = phases.GetArrayElementAtIndex(i);
            var active = phase.FindPropertyRelative("active");
            var duration = phase.FindPropertyRelative("duration");
            var random = phase.FindPropertyRelative("durationRandom");
            var randomEnabled = random.FindPropertyRelative("enabled");
            EditorGUI.DrawRect(new Rect(rect.x, rect.y - 1, rect.width, Row - 3),
                active.boolValue ? new Color(.15f, .55f, .28f, .2f) : new Color(.4f, .4f, .4f, .18f));
            EditorGUI.LabelField(new Rect(rect.x + 4, rect.y, 58, Line), "Phase " + (i + 1));
            var toggle = new Rect(rect.x + 64, rect.y, 45, Line);
            EditorGUI.BeginChangeCheck();
            bool on = GUI.Toggle(toggle, active.boolValue, active.boolValue ? "ON" : "OFF", EditorStyles.miniButton);
            if (EditorGUI.EndChangeCheck()) active.boolValue = on;
            using (new EditorGUI.DisabledScope(i == 0))
                if (GUI.Button(new Rect(rect.xMax - 72, rect.y, 23, Line), "↑")) { move = i; destination = i - 1; }
            using (new EditorGUI.DisabledScope(i == phases.arraySize - 1))
                if (GUI.Button(new Rect(rect.xMax - 48, rect.y, 23, Line), "↓")) { move = i; destination = i + 1; }
            if (GUI.Button(new Rect(rect.xMax - 24, rect.y, 23, Line), "×")) remove = i;
            rect.y += Line + 2;
            EditorGUI.BeginChangeCheck();
            bool useRandom = GUI.Toggle(new Rect(rect.x + 4, rect.y, 64, Line), randomEnabled.boolValue, "Random", EditorStyles.miniButton);
            if (EditorGUI.EndChangeCheck())
            {
                randomEnabled.boolValue = useRandom;
                if (useRandom && !random.FindPropertyRelative("initialized").boolValue)
                {
                    random.FindPropertyRelative("initialized").boolValue = true;
                    random.FindPropertyRelative("min").floatValue = Mathf.Max(0, duration.floatValue);
                    random.FindPropertyRelative("max").floatValue = Mathf.Max(0, duration.floatValue);
                }
            }
            float x = rect.x + 74, width = Mathf.Max(20, rect.width - 78);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 40;
            if (randomEnabled.boolValue)
            {
                var min = random.FindPropertyRelative("min"); var max = random.FindPropertyRelative("max");
                EditorGUI.BeginChangeCheck();
                float low = EditorGUI.FloatField(new Rect(x, rect.y, width / 2 - 3, Line), "Min s", min.floatValue);
                float high = EditorGUI.FloatField(new Rect(x + width / 2 + 3, rect.y, width / 2 - 3, Line), "Max s", max.floatValue);
                if (EditorGUI.EndChangeCheck()) { min.floatValue = Mathf.Max(0, low); max.floatValue = Mathf.Max(0, high); }
            }
            else
            {
                EditorGUI.BeginChangeCheck();
                float seconds = EditorGUI.FloatField(new Rect(x, rect.y, width, Line), "Time s", duration.floatValue);
                if (EditorGUI.EndChangeCheck()) duration.floatValue = Mathf.Max(0, seconds);
            }
            EditorGUIUtility.labelWidth = oldLabelWidth;
            rect.y += Row - Line - 2;
        }
        if (phases.arraySize == 0)
        {
            EditorGUI.HelpBox(new Rect(rect.x, rect.y, rect.width, 36), "Empty sequence: the attack finishes immediately after Telegraph.", MessageType.Info);
            rect.y += 38;
        }
        DrawTimeline(rect, phases);
        rect.y += Line + 5;
        if (GUI.Button(rect, "+ Add Phase"))
        {
            int index = phases.arraySize;
            phases.InsertArrayElementAtIndex(index);
            var phase = phases.GetArrayElementAtIndex(index);
            phase.FindPropertyRelative("active").boolValue = true;
            phase.FindPropertyRelative("duration").floatValue = .5f;
            var random = phase.FindPropertyRelative("durationRandom");
            random.FindPropertyRelative("enabled").boolValue = false;
            random.FindPropertyRelative("initialized").boolValue = false;
            random.FindPropertyRelative("min").floatValue = .5f;
            random.FindPropertyRelative("max").floatValue = .5f;
        }
        else if (remove >= 0) phases.DeleteArrayElementAtIndex(remove);
        else if (move >= 0) phases.MoveArrayElement(move, destination);
        EditorGUI.EndProperty();
    }
    private static float Duration(SerializedProperty phase)
    {
        var range = phase.FindPropertyRelative("durationRandom");
        float value = range.FindPropertyRelative("enabled").boolValue
            ? (range.FindPropertyRelative("min").floatValue + range.FindPropertyRelative("max").floatValue) * .5f
            : phase.FindPropertyRelative("duration").floatValue;
        return float.IsFinite(value) ? Mathf.Max(0, value) : 0;
    }
    private static void DrawTimeline(Rect rect, SerializedProperty phases)
    {
        float total = 0;
        for (int i = 0; i < phases.arraySize; i++) total += Duration(phases.GetArrayElementAtIndex(i));
        float x = rect.x;
        for (int i = 0; i < phases.arraySize && total > 0; i++)
        {
            var phase = phases.GetArrayElementAtIndex(i);
            float width = rect.width * Duration(phase) / total;
            EditorGUI.DrawRect(new Rect(x, rect.y, Mathf.Max(0, width - 1), Line),
                phase.FindPropertyRelative("active").boolValue ? new Color(.12f, .55f, .28f) : new Color(.25f, .25f, .25f));
            x += width;
        }
        GUI.Label(rect, new GUIContent(total > 0 ? $"{total:0.##} s (mean durations)" : "Zero duration: immediate completion",
            "Timeline uses fixed durations or the midpoint of random ranges; it never samples gameplay RNG."), EditorStyles.centeredGreyMiniLabel);
    }
}
