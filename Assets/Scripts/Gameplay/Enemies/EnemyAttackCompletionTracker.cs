// Tracks child attack scheduling, not the lifetime of ordinary bullets or visual effects.
public sealed class EnemyAttackCompletionTracker
{
    private readonly EnemyAttackCompletionTracker parent;
    public readonly bool TrackPatternLifetime;
    public EnemyAttackCompletionTracker(EnemyAttackCompletionTracker parent = null, bool trackPatternLifetime = false)
    { this.parent = parent; TrackPatternLifetime = trackPatternLifetime; }
    public int PendingChildAttacks { get; private set; }
    public bool IsComplete => PendingChildAttacks == 0;
    public void BeginChild() { PendingChildAttacks++; parent?.BeginChild(); }
    public void EndChild() { if (PendingChildAttacks <= 0) return; PendingChildAttacks--; parent?.EndChild(); }
}

public interface IEnemyAttackCompletionReceiver
{
    void SetAttackCompletionTracker(EnemyAttackCompletionTracker tracker);
}
