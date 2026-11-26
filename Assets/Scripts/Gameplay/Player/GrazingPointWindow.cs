using System.Collections.Generic;

internal sealed class GrazingPointWindow
{
    private readonly List<double> expirations = new(20);
    public int Count => expirations.Count;

    public void Tick(double now, int capacity)
    {
        for (int i = expirations.Count - 1; i >= 0; i--)
            if (expirations[i] <= now) expirations.RemoveAt(i);
        if (expirations.Count > capacity)
            expirations.RemoveRange(0, expirations.Count - capacity);
    }

    public void Add(double now, float duration, int capacity)
    {
        Tick(now, capacity);
        if (expirations.Count == capacity) expirations.RemoveAt(0);
        expirations.Add(now + duration);
    }

    public void Clear() => expirations.Clear();

    public float[] Capture(double now)
    {
        var remaining = new List<float>(expirations.Count);
        foreach (double expiry in expirations)
            if (expiry > now) remaining.Add((float)(expiry - now));
        return remaining.ToArray();
    }

    public void Restore(float[] remaining, double now, int capacity)
    {
        Clear();
        if (remaining == null) return;
        for (int i = 0; i < remaining.Length; i++)
            if (remaining[i] > 0f) expirations.Add(now + remaining[i]);
        Tick(now, capacity);
    }
}
