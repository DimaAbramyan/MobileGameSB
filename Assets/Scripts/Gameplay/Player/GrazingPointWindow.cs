using System;

internal sealed class GrazingPointWindow
{
    private double nextDecay;
    public int Count { get; private set; }

    public bool Tick(double now, float interval, int pointsPerStep)
    {
        if (Count == 0 || now < nextDecay) return false;

        double steps = Math.Floor((now - nextDecay) / interval) + 1d;
        double lost = steps * pointsPerStep;
        if (lost >= Count) Clear();
        else
        {
            Count -= (int)lost;
            nextDecay += steps * interval;
        }
        return true;
    }

    public bool Add(double now, float interval, int pointsPerStep, int capacity)
    {
        Tick(now, interval, pointsPerStep);
        bool received = Count < capacity;
        if (received) Count++;
        nextDecay = now + interval;
        return received;
    }

    public void ChangeInterval(double difference)
    {
        if (Count > 0) nextDecay += difference;
    }

    public void Limit(int capacity)
    {
        Count = Math.Min(Count, capacity);
        if (Count == 0) Clear();
    }

    public void LoseFraction(float fraction)
    {
        Count = (int)Math.Floor(Count * (1m - (decimal)fraction));
        if (Count == 0) Clear();
    }

    public void Clear()
    {
        Count = 0;
        nextDecay = 0d;
    }

    public float Remaining(double now) => Count > 0 ? (float)Math.Max(0d, nextDecay - now) : 0f;

    public void Restore(int count, float remaining, double now, int capacity)
    {
        Count = Math.Max(0, Math.Min(count, capacity));
        nextDecay = Count > 0 ? now + remaining : 0d;
    }
}
