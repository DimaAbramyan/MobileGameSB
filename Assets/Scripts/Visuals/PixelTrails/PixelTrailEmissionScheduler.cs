using System;

/// <summary>One particle per event. Enumerates positions without allocating a list or a callback.</summary>
public sealed class PixelTrailEmissionScheduler
{
    private double distanceCarry, timeCarry;
    private double first, period;
    private int remaining;
    private uint sequence, nextSequence;
    public int DroppedEvents { get; private set; }

    public void Reset() { distanceCarry = timeCarry = 0; remaining = 0; }

    public void Prepare(float distance, float duration, PixelTrailProfile profile)
        => PrepareScaled(distance, duration, profile, 1f, false);

    public void PrepareScaled(float distance, float duration, PixelTrailProfile profile, float scale, bool sustainStationary)
    {
        bool stationaryFallback = sustainStationary && distance <= .000001f;
        float rate = stationaryFallback && profile.emissionRate <= 0 ? profile.stationaryEmissionRate : profile.emissionRate;
        PrepareCore(distance, duration, profile.emissionMultiplier * scale,
            profile.emissionMode != PixelTrailEmissionMode.Time,
            (profile.emissionMode != PixelTrailEmissionMode.Distance || stationaryFallback) && rate > 0,
            profile.emissionSpacing, rate, sustainStationary || profile.stationaryEmission, profile.maxEmissionsPerFrame);
    }

    public void PrepareLegacyScaled(float distance, float duration, PixelTrailProfile profile, float scale, int budget)
        => PrepareCore(distance, duration, scale, true, profile.stationaryEmissionRate > 0,
            profile.cellSize, profile.stationaryEmissionRate, true, budget);

    private void PrepareCore(float distance, float duration, float multiplier, bool byDistance, bool byTime,
        float emissionSpacing, float rate, bool stationaryEmission, int budget)
    {
        remaining = 0;
        DroppedEvents = 0;
        if (duration <= 0) return;
        if (multiplier <= 0 || float.IsNaN(multiplier) || float.IsInfinity(multiplier)) { Reset(); return; }
        if (!stationaryEmission && distance <= .000001f)
        {
            timeCarry = 0;
            return;
        }
        double spacing = emissionSpacing / (double)multiplier;
        double interval = byTime ? 1.0 / (rate * (double)multiplier) : double.PositiveInfinity;
        double distanceFraction = byDistance && distance > 0 ? (spacing - distanceCarry) / distance : double.PositiveInfinity;
        double timeFraction = byTime ? (interval - timeCarry) / duration : double.PositiveInfinity;
        first = Math.Max(0, Math.Min(distanceFraction, timeFraction));
        period = Math.Min(byDistance && distance > 0 ? spacing / distance : double.PositiveInfinity,
            byTime ? interval / duration : double.PositiveInfinity);
        if (first > 1.0 + 1e-7 || double.IsInfinity(period))
        {
            if (byDistance) distanceCarry += distance;
            if (byTime) timeCarry += duration;
            return;
        }
        // At most one threshold event at a shared boundary; both accumulators reset together.
        double total = Math.Floor((1.0 + 1e-7 - first) / period) + 1;
        double last = Math.Min(1.0, first + (total - 1) * period);
        distanceCarry = byDistance ? distance * (1.0 - last) : 0;
        timeCarry = byTime ? duration * (1.0 - last) : 0;
        remaining = (int)Math.Min(total, Math.Max(0, budget));
        double skipped = total - remaining;
        DroppedEvents = (int)Math.Min(skipped, int.MaxValue);
        first += skipped * period; // Keep recent births, discard backlog without iterating it.
        nextSequence = unchecked(sequence + (uint)(skipped % uint.MaxValue) + 1);
        sequence = unchecked(sequence + (uint)(total % uint.MaxValue));
    }

    public bool TryNext(out float fraction, out uint id)
    {
        fraction = 0; id = 0;
        if (remaining == 0) return false;
        fraction = (float)Math.Min(1.0, first);
        id = nextSequence++;
        first += period;
        remaining--;
        return true;
    }
}
