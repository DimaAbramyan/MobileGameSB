using UnityEngine;

internal static class ShieldDischargeVisual
{
    private const int Segments = 48;
    private const float Lifetime = .18f;

    internal static void Show(Vector3 center, float radius)
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) return;

        var effect = new GameObject("Shield Discharge");
        effect.transform.position = center;
        var ring = effect.AddComponent<LineRenderer>();
        var material = new Material(shader);
        ring.sharedMaterial = material;
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.sortingOrder = 100;
        ring.positionCount = Segments;
        ring.startWidth = ring.endWidth = .045f;
        ring.startColor = ring.endColor = new Color(.42f, .9f, 1f, .65f);
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * (2f * Mathf.PI / Segments);
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }

        Object.Destroy(effect, Lifetime);
        Object.Destroy(material, Lifetime);
    }
}
