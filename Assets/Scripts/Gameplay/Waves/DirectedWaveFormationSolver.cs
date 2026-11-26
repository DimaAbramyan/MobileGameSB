using UnityEngine;

internal readonly struct DirectedWaveFormationSettings
{
    public readonly DirectedWaveWingBendSettings wingBend;
    public readonly bool frozen;
    public readonly DirectedWaveFormationLayout layout;
    public readonly DirectedWaveCoordinateSpace coordinateSpace;
    public readonly Vector3 center;
    public readonly Vector2 spacing;
    public readonly int columns;
    public readonly int rows;
    public readonly float arcRadius;
    public readonly float arcDegrees;
    public readonly float shapeRadius;
    public readonly Vector2 shapeFlattening;
    public readonly Vector3[] customPoints;
    public readonly Transform pointsRoot;
    public readonly Transform subWaveTransform;
    public readonly Transform spawnPoint;
    public readonly int enemyCount;
    public readonly Vector2 offsetStep;
    public readonly DirectedWaveFormationOffsetOrigin offsetOrigin;
    public readonly DirectedWaveFormationCenterOffsetMode centerOffsetMode;

    public DirectedWaveFormationSettings(
        bool frozen,
        DirectedWaveFormationLayout layout,
        DirectedWaveCoordinateSpace coordinateSpace,
        Vector3 center,
        Vector2 spacing,
        int columns,
        int rows,
        float arcRadius,
        float arcDegrees,
        float shapeRadius,
        Vector2 shapeFlattening,
        Vector3[] customPoints,
        Transform pointsRoot,
        Transform subWaveTransform,
        Transform spawnPoint,
        int enemyCount,
        Vector2 offsetStep = default,
        DirectedWaveFormationOffsetOrigin offsetOrigin = DirectedWaveFormationOffsetOrigin.Middle,
        DirectedWaveFormationCenterOffsetMode centerOffsetMode = DirectedWaveFormationCenterOffsetMode.Linear,
        DirectedWaveWingBendSettings wingBend = default)
    {
        this.wingBend = wingBend;
        this.frozen = frozen;
        this.layout = layout;
        this.coordinateSpace = coordinateSpace;
        this.center = center;
        this.spacing = spacing;
        this.columns = columns;
        this.rows = rows;
        this.arcRadius = arcRadius;
        this.arcDegrees = arcDegrees;
        this.shapeRadius = shapeRadius;
        this.shapeFlattening = shapeFlattening;
        this.customPoints = customPoints;
        this.pointsRoot = pointsRoot;
        this.subWaveTransform = subWaveTransform;
        this.spawnPoint = spawnPoint;
        this.enemyCount = enemyCount;
        this.offsetStep = offsetStep;
        this.offsetOrigin = offsetOrigin;
        this.centerOffsetMode = centerOffsetMode;
    }
}

internal static class DirectedWaveFormationSolver
{
    public static Vector3 GetPosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        return GetPosition(index, settings, CreateWingBend(settings));
    }

    public static Vector3 GetPosition(int index, in DirectedWaveFormationSettings settings,
        in DirectedWaveWingBend bend)
    {
        if (settings.frozen)
            return GetTransformPosition(index, settings);

        Vector3 localPosition = GetLocalPosition(index, settings);
        if (settings.layout == DirectedWaveFormationLayout.TransformPoints)
            return localPosition;
        return ToWorld(bend.Apply(localPosition), settings);
    }

    public static DirectedWaveWingBend CreateWingBend(in DirectedWaveFormationSettings settings)
    {
        if (settings.frozen || !settings.wingBend.enabled
            || !DirectedWaveWingBend.Supports(settings.layout) || settings.enemyCount <= 0
            || (settings.wingBend.leftAngle == 0f && settings.wingBend.rightAngle == 0f))
            return default;

        var bounds = new Bounds(GetLocalPosition(0, settings), Vector3.zero);
        for (int i = 1; i < settings.enemyCount; i++)
            bounds.Encapsulate(GetLocalPosition(i, settings));
        return new DirectedWaveWingBend(settings.wingBend, settings.layout, settings.center, bounds);
    }

    public static void GetPositions(System.Span<Vector3> positions, in DirectedWaveFormationSettings settings)
    {
        var bend = CreateWingBend(settings);
        for (int i = 0; i < positions.Length; i++)
            positions[i] = GetPosition(i, settings, bend);
    }

    private static Vector3 GetLocalPosition(int index, in DirectedWaveFormationSettings settings)
    {
        Vector3 localPosition = settings.layout switch
        {
            DirectedWaveFormationLayout.VerticalLine =>
                GetVerticalLinePosition(index, settings),
            DirectedWaveFormationLayout.Grid =>
                GetGridPosition(index, settings),
            DirectedWaveFormationLayout.VShape =>
                GetVShapePosition(index, settings),
            DirectedWaveFormationLayout.Arc =>
                GetArcPosition(index, settings),
            DirectedWaveFormationLayout.Circle =>
                GetCirclePosition(index, settings),
            DirectedWaveFormationLayout.Triangle =>
                GetPolygonPosition(index, settings),
            DirectedWaveFormationLayout.Square =>
                GetPolygonPosition(index, settings),
            DirectedWaveFormationLayout.Diamond =>
                GetPolygonPosition(index, settings),
            DirectedWaveFormationLayout.CustomPoints =>
                GetCustomPosition(index, settings),
            DirectedWaveFormationLayout.TransformPoints =>
                GetTransformPosition(index, settings),
            _ => GetHorizontalLinePosition(index, settings)
        };

        Vector3 offset = DirectedWaveFormationOffset.Evaluate(index, settings.enemyCount,
            settings.offsetStep, settings.offsetOrigin, settings.centerOffsetMode);
        if (settings.layout == DirectedWaveFormationLayout.TransformPoints)
            return localPosition + ToWorld(offset, settings) - ToWorld(Vector3.zero, settings);

        return localPosition + offset;
    }

    private static Vector3 GetHorizontalLinePosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        float offset = (settings.enemyCount - 1) * settings.spacing.x * 0.5f;
        return settings.center
            + new Vector3(index * settings.spacing.x - offset, 0f, 0f);
    }

    private static Vector3 GetVerticalLinePosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        float offset = (settings.enemyCount - 1) * settings.spacing.y * 0.5f;
        return settings.center
            + new Vector3(0f, offset - index * settings.spacing.y, 0f);
    }

    private static Vector3 GetGridPosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        int safeColumns = Mathf.Max(1, settings.columns);
        int safeRows = Mathf.Max(1, settings.rows);
        int column = index % safeColumns;
        int row = Mathf.Min(index / safeColumns, safeRows - 1);
        int usedRows = Mathf.Min(
            safeRows,
            Mathf.CeilToInt(settings.enemyCount / (float)safeColumns));
        float xOffset = (safeColumns - 1) * settings.spacing.x * 0.5f;
        float yOffset = (usedRows - 1) * settings.spacing.y * 0.5f;

        return settings.center
            + new Vector3(
                column * settings.spacing.x - xOffset,
                yOffset - row * settings.spacing.y,
                0f);
    }

    private static Vector3 GetVShapePosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        if (index == 0)
            return settings.center;

        int pairIndex = (index + 1) / 2;
        float side = index % 2 == 0 ? 1f : -1f;
        return settings.center
            + new Vector3(
                side * pairIndex * settings.spacing.x,
                -pairIndex * settings.spacing.y,
                0f);
    }

    private static Vector3 GetArcPosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        if (settings.enemyCount <= 1)
            return settings.center + Vector3.up * settings.arcRadius;

        float halfArc = settings.arcDegrees * 0.5f;
        float angle = Mathf.Lerp(
            -halfArc,
            halfArc,
            index / (settings.enemyCount - 1f));
        float radians = (90f + angle) * Mathf.Deg2Rad;
        return settings.center
            + new Vector3(
                Mathf.Cos(radians) * settings.arcRadius,
                Mathf.Sin(radians) * settings.arcRadius,
                0f);
    }

    private static Vector3 GetCirclePosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        int count = Mathf.Max(1, settings.enemyCount);
        if (count <= 1)
            return settings.center;

        float angle = 90f - 360f * index / count;
        float radians = angle * Mathf.Deg2Rad;
        Vector2 flattening = GetSafeShapeFlattening(settings);
        return settings.center
            + new Vector3(
                Mathf.Cos(radians) * settings.shapeRadius * flattening.x,
                Mathf.Sin(radians) * settings.shapeRadius * flattening.y,
                0f);
    }

    private static Vector3 GetPolygonPosition(int index, in DirectedWaveFormationSettings settings)
    {
        System.Span<Vector3> vertices = stackalloc Vector3[4];
        int count = settings.layout == DirectedWaveFormationLayout.Triangle ? 3 : 4;
        if (settings.layout == DirectedWaveFormationLayout.Triangle)
            GetTriangleVertices(settings, vertices);
        else if (settings.layout == DirectedWaveFormationLayout.Square)
            GetSquareVertices(settings, vertices);
        else
            GetDiamondVertices(settings, vertices);
        return GetPolygonPerimeterPosition(index, vertices.Slice(0, count), settings);
    }

    private static Vector3 GetPolygonPerimeterPosition(
        int index,
        System.ReadOnlySpan<Vector3> vertices,
        in DirectedWaveFormationSettings settings)
    {
        int count = Mathf.Max(1, settings.enemyCount);
        if (count <= 1 || vertices.Length == 0)
            return settings.center;

        float totalLength = 0f;
        for (int i = 0; i < vertices.Length; i++)
        {
            totalLength += Vector3.Distance(
                vertices[i],
                vertices[(i + 1) % vertices.Length]);
        }

        if (totalLength <= 0.0001f)
            return vertices[0];

        float remaining = totalLength * index / count;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 from = vertices[i];
            Vector3 to = vertices[(i + 1) % vertices.Length];
            float edgeLength = Vector3.Distance(from, to);
            if (remaining <= edgeLength)
            {
                float time = edgeLength <= 0.0001f
                    ? 0f
                    : remaining / edgeLength;
                return Vector3.LerpUnclamped(from, to, time);
            }

            remaining -= edgeLength;
        }

        return vertices[0];
    }

    private static void GetTriangleVertices(
        in DirectedWaveFormationSettings settings, System.Span<Vector3> vertices)
    {
        Vector2 flattening = GetSafeShapeFlattening(settings);
        vertices[0] = GetShapePoint(90f, flattening, settings);
        vertices[1] = GetShapePoint(210f, flattening, settings);
        vertices[2] = GetShapePoint(330f, flattening, settings);
    }

    private static void GetSquareVertices(
        in DirectedWaveFormationSettings settings, System.Span<Vector3> vertices)
    {
        Vector2 flattening = GetSafeShapeFlattening(settings);
        float x = settings.shapeRadius * flattening.x;
        float y = settings.shapeRadius * flattening.y;
        vertices[0] = settings.center + new Vector3(-x, y, 0f);
        vertices[1] = settings.center + new Vector3(x, y, 0f);
        vertices[2] = settings.center + new Vector3(x, -y, 0f);
        vertices[3] = settings.center + new Vector3(-x, -y, 0f);
    }

    private static void GetDiamondVertices(
        in DirectedWaveFormationSettings settings, System.Span<Vector3> vertices)
    {
        Vector2 flattening = GetSafeShapeFlattening(settings);
        vertices[0] = settings.center + Vector3.up * settings.shapeRadius * flattening.y;
        vertices[1] = settings.center + Vector3.right * settings.shapeRadius * flattening.x;
        vertices[2] = settings.center + Vector3.down * settings.shapeRadius * flattening.y;
        vertices[3] = settings.center + Vector3.left * settings.shapeRadius * flattening.x;
    }

    private static Vector3 GetShapePoint(
        float angleDegrees,
        Vector2 flattening,
        in DirectedWaveFormationSettings settings)
    {
        float radians = angleDegrees * Mathf.Deg2Rad;
        return settings.center
            + new Vector3(
                Mathf.Cos(radians) * settings.shapeRadius * flattening.x,
                Mathf.Sin(radians) * settings.shapeRadius * flattening.y,
                0f);
    }

    private static Vector2 GetSafeShapeFlattening(
        in DirectedWaveFormationSettings settings)
    {
        return new Vector2(
            Mathf.Max(0.01f, settings.shapeFlattening.x),
            Mathf.Max(0.01f, settings.shapeFlattening.y));
    }

    private static Vector3 GetCustomPosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        if (settings.customPoints == null || settings.customPoints.Length == 0)
            return GetHorizontalLinePosition(index, settings);

        if (index < settings.customPoints.Length)
            return settings.customPoints[index];

        return settings.customPoints[settings.customPoints.Length - 1];
    }

    private static Vector3 GetTransformPosition(
        int index,
        in DirectedWaveFormationSettings settings)
    {
        if (settings.pointsRoot == null || settings.pointsRoot.childCount == 0)
        {
            return ToWorld(
                GetHorizontalLinePosition(index, settings),
                settings);
        }

        int safeIndex = Mathf.Clamp(index, 0, settings.pointsRoot.childCount - 1);
        return settings.pointsRoot.GetChild(safeIndex).position;
    }

    private static Vector3 ToWorld(
        Vector3 position,
        in DirectedWaveFormationSettings settings)
    {
        return settings.coordinateSpace switch
        {
            DirectedWaveCoordinateSpace.LocalToSpawnPoint
                when settings.spawnPoint != null =>
                settings.spawnPoint.TransformPoint(position),
            DirectedWaveCoordinateSpace.LocalToSubWave
                when settings.subWaveTransform != null =>
                settings.subWaveTransform.TransformPoint(position),
            _ => position
        };
    }
}
