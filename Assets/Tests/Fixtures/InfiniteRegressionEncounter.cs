#if UNITY_EDITOR
using UnityEngine;

public sealed class InfiniteRegressionEncounter : MonoBehaviour, IWaveEncounter
{
    public WaveManager Owner { get; private set; }
    public void Init(WaveManager manager) { Owner = manager; }
}
#endif

