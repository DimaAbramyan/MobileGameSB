/// <summary>CPU measurements of this system only; not GPU timings or frame-wide allocation totals.</summary>
public struct PixelTrailMetrics
{
    public int ActiveLogicalParticles;
    public int VisibleGridCells;
    public float EmittedPerSecond;
    public int DroppedEmissions;
    public double ParticleUpdateMilliseconds;
    public double MeshBuildMilliseconds;
    public double TotalCpuMilliseconds;
    public long ManagedAllocatedBytes;
}
