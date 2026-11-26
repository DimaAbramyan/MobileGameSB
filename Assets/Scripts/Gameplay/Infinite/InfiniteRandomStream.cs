// Versioned integer PRNG shared with level generation. Each caller owns its stream/seed.
public struct InfiniteRandomStream
{
    private ulong state;
    public InfiniteRandomStream(ulong seed) { state = seed; }
    public ulong Next()
    {
        unchecked
        {
            ulong z = (state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
    public double Unit() => (Next() >> 11) * (1d / 9007199254740992d);
}
