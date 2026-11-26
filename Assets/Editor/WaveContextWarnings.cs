using UnityEditor;
using UnityEngine;

// Editor-only predicates. Read serialized display data; never resolve/copy runtime configurations.
public static class WaveContextWarnings
{
    private static readonly GUIContent warningContent = new();
    public static float Height(string message)
    {
        if (message == null) return 0f;
        warningContent.text = message;
        return Mathf.Max(56f, EditorStyles.helpBox.CalcHeight(warningContent, Mathf.Max(100f, EditorGUIUtility.currentViewWidth - 100f))) + 2f;
    }
    public const string LaserNeedsRotation = "Follow Layout Rotation включён, но Layout Rotation выключен: направление активного луча не поворачивается.";
    public const string LaserLocksDirection = "Layout Rotation меняет новые выстрелы. Активный Laser сохраняет угол: включите Follow Layout Rotation, если он должен вращаться.";
    public const string RandomOverridesSpeed = "Initial Speed = Random: выбранный диапазон заменяет Override Projectile Base Speed и его рандомизацию.";
    public const string BoundaryDisabled = "Не выбрана ни одна Trigger Boundary: этот Child Attack не регистрируется и не запускается.";
    public const string ParentNeverDestroyed = "Until Parent Destroyed игнорирует Destroy Parent. Родитель должен завершиться по времени жизни или внешнему событию.";
    public const string SectorClosesTwice = "Sector включает обе границы: при полном круге первый и последний луч совпадают. Radial распределяет направления без повторения границы.";
    public const string CompletionFlagIgnored = "Снятый флаг не отключает завершение: SubWave всё равно заканчивается, когда спавн завершён и все созданные враги уничтожены.";

    public static string LaserFollow(bool isLaser, bool rotates, bool follow, bool completeRotation)
    {
        // The existing Laser drawer already explains invalid Complete Full Rotation combinations.
        if (!isLaser || completeRotation) return null;
        if (follow && !rotates) return LaserNeedsRotation;
        return rotates && !follow ? LaserLocksDirection : null;
    }
    public static string RandomSpeed(bool isLaser, bool random, bool hasOverride)
        => !isLaser && random && hasOverride ? RandomOverridesSpeed : null;
    public static string Boundary(bool onEvent, bool screenBoundary, int selection, int legacy)
        => onEvent && screenBoundary && EnemyChildAttackBoundarySelection.Resolve(selection, (EnemyChildAttackBoundary)legacy) == EnemyChildAttackBoundaries.None ? BoundaryDisabled : null;
    public static string Parent(bool untilDestroyed, bool destroyParent) => untilDestroyed && destroyParent ? ParentNeverDestroyed : null;
    public static string Sector(bool sector, bool simultaneous, int count, float from, float to, bool randomized)
        => sector && simultaneous && count > 1 && !randomized && float.IsFinite(from) && float.IsFinite(to) && Mathf.Abs(to - from) >= 360f ? SectorClosesTwice : null;
    public static string Completion(bool flag) => flag ? null : CompletionFlagIgnored;
    private static bool B(SerializedProperty p, string field) => p.FindPropertyRelative(field)?.boolValue == true;
    private static int I(SerializedProperty p, string field) => p.FindPropertyRelative(field)?.intValue ?? 0;
    // Mixed selections must never claim a specific object's configuration is effective.
    public static string Shooting(SerializedProperty p, bool projectile)
    {
        if (p == null || p.hasMultipleDifferentValues) return null;
        bool laser = I(p, "projectileType") == (int)EnemyProjectileType.Laser;
        if (projectile) return RandomSpeed(laser, I(p, "initialSpeedMode") == (int)EnemyProjectileInitialSpeedMode.Random, B(p, "overrideProjectileBaseSpeed"));
        // Legacy rotation is migrated at runtime; don't infer it from the new bool alone.
        if (I(p, "emissionLayoutVersion") < 1) return null;
        if (B(p, "layoutRotationEnabled"))
        {
            var speed = p.FindPropertyRelative("rotation.rotationSpeedDegreesPerSecond");
            if (speed == null || !float.IsFinite(speed.floatValue) || speed.floatValue <= 0f) return null;
        }
        return LaserFollow(laser, B(p, "layoutRotationEnabled"), B(p, "laser.followLayoutRotation"), B(p, "laser.completeFullRotationBeforeEndingAttack"));
    }
    public static MessageType ShootingSeverity(string message) => message == LaserNeedsRotation ? MessageType.Warning : MessageType.Info;
    public static string Child(SerializedProperty p)
    {
        if (p == null || p.hasMultipleDifferentValues) return null;
        return Boundary(I(p,"triggerMode") == (int)EnemyChildAttackTriggerMode.OnEvent,
            I(p,"eventType") == (int)EnemyChildAttackEvent.OnScreenBoundaryReached, I(p,"triggerBoundaries"), I(p,"boundary"))
            ?? Parent(I(p,"repeatMode") == (int)EnemyChildAttackRepeatMode.UntilParentDestroyed, B(p,"destroyParent"));
    }
    public static string Layout(SerializedProperty p)
    {
        if (p == null || p.hasMultipleDifferentValues) return null;
        return Sector(I(p,"type") == (int)EnemyEmissionLayoutType.Sector, I(p,"launchMode") == (int)EnemySectorLaunchMode.Simultaneous,
            I(p,"directionsCount"), p.FindPropertyRelative("startAngle").floatValue, p.FindPropertyRelative("endAngle").floatValue,
            B(p,"directionsCountRandom.enabled") || B(p,"startAngleRandom.enabled") || B(p,"endAngleRandom.enabled"));
    }
    public static void Draw(ref Rect position, string message, MessageType type)
    {
        if (message == null) return;
        position.height = Height(message) - 2f;
        EditorGUI.HelpBox(position, message, type);
        position.y += position.height + 2f;
    }
}
