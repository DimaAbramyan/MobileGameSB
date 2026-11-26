using System.Collections.Generic;
using UnityEngine;

// Uses the owner's existing layout clock, never the ship's visual Facing.
public interface IEnemyLayoutRotationSource
{
    float LayoutRotationTime(float time);
    bool RotateOnlyDuringAttack { get; }
    float LayoutRotationRate { get; }
    float LayoutPredictionRate { get; }
    EnemyLayoutLaserActivity LayoutLasers { get; }
}

public sealed class EnemyLayoutLaserActivity
{
    public sealed class Interval
    {
        public float Start, End;
        public bool Cancelled, PredictionOnly;
        public EnemyLaserActivityTimeline RotationPhases;
        public bool TryRange(float from, float to, out float start, out float end)
        {
            start = Mathf.Max(from, Start); end = Mathf.Min(to, End);
            if (Cancelled || start >= end) return false;
            if (RotationPhases == null) return true;
            if (!RotationPhases.TryGetActiveRange(start - Start, end - Start, out float begin, out float finish)) return false;
            start = Start + begin; end = Start + finish; return true;
        }
    }
    private readonly List<Interval> intervals = new();
    public Interval Register(float start, float end, bool predictionOnly = false)
    { var interval = new Interval { Start = start, End = end, PredictionOnly = predictionOnly }; intervals.Add(interval); return interval; }
    public bool Pending(float time)
    {
        for (int i = intervals.Count - 1; i >= 0; i--)
            if (intervals[i].Cancelled || intervals[i].End <= time) intervals.RemoveAt(i);
        foreach (var interval in intervals) if (!interval.PredictionOnly) return true;
        return false;
    }
    public bool HasPredictions
    {
        get { foreach (var interval in intervals) if (interval.PredictionOnly && !interval.Cancelled) return true; return false; }
    }
    public bool HasPhaseGates
    {
        get { foreach (var interval in intervals) if (!interval.Cancelled && interval.RotationPhases != null) return true; return false; }
    }
    // Union of active intervals: overlapping lasers must not accelerate the clock.
    public float ActiveDelta(float from, float to, bool includePredictions = false)
    {
        float result = 0f, cursor = from;
        while (cursor < to)
        {
            float start = to, end = to;
            foreach (var interval in intervals)
            {
                if ((!includePredictions && interval.PredictionOnly) || !interval.TryRange(cursor, to, out float begin, out float finish)) continue;
                if (begin < start) { start = begin; end = finish; }
                else if (begin == start) end = Mathf.Max(end, finish);
            }
            if (start >= to) break;
            if (end <= start) break;
            result += Mathf.Min(to, end) - start; cursor = end;
        }
        return result;
    }
    public void Clear() => intervals.Clear();
}

// One pattern's layout state. Runtime and Preview use this same clock and phase union.
public sealed class EnemyPatternLayoutRotation : IEnemyLayoutRotationSource
{
    private readonly EnemyRotationSettings settings;
    private float stamp, elapsed;
    private int attacks;
    private bool running = true, finishing;
    public float Rate = 1f;
    public bool Suspended;
    public EnemyLayoutLaserActivity LayoutLasers { get; } = new();
    public bool RotateOnlyDuringAttack => settings.RotateOnlyDuringAttack;
    public float LayoutRotationRate => Rate;
    public float LayoutPredictionRate => !Suspended && running ? Rate : 0f;
    public EnemyPatternLayoutRotation(EnemyRotationSettings settings, float time)
    { this.settings = settings; stamp = time; }
    public float LayoutRotationTime(float time)
    {
        if (time <= stamp) return elapsed;
        bool pending = LayoutLasers.Pending(stamp);
        if (running && !Suspended)
        {
            float delta = time - stamp;
            if (RotateOnlyDuringAttack)
                delta = pending || LayoutLasers.HasPredictions ? LayoutLasers.ActiveDelta(stamp, time)
                    : attacks > 0 ? delta : 0f;
            elapsed += delta * Rate;
        }
        stamp = time;
        if (finishing && attacks == 0 && !LayoutLasers.Pending(time))
        {
            Finish();
        }
        return elapsed;
    }
    private void Finish()
    {
        finishing = false;
        if (settings.OnAttackFinished == EnemyLayoutRotationOnAttackFinished.ResetRotation) elapsed = 0;
        if (RotateOnlyDuringAttack || settings.OnAttackFinished != EnemyLayoutRotationOnAttackFinished.ContinueRotation) running = false;
    }
    public void Begin(float time) { LayoutRotationTime(time); attacks++; running = true; finishing = false; }
    public void End(float time)
    {
        LayoutRotationTime(time); attacks = Mathf.Max(0, attacks - 1); finishing = true;
        if (attacks == 0 && !LayoutLasers.Pending(time)) Finish();
    }
    public void Pause(float time) { LayoutRotationTime(time); running = false; }
    public void Resume(float time) { LayoutRotationTime(time); running = true; }
    public void Restart(float time) { stamp = time; elapsed = 0; running = true; }
    public void Reenable(float time) { stamp = time; attacks = 0; finishing = false; LayoutLasers.Clear(); if (settings.ResetRotationOnEnable) elapsed = 0; running = true; }
}
