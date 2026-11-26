using UnityEngine;

/// <summary>Optional driver used only by the isolated motion demonstration scene.</summary>
public sealed class PixelTrailMotionDemo : MonoBehaviour
{
    public Transform ship;
    public PixelTrailEmitter emitter;
    public bool move = true;
    private Vector3 origin;
    private float elapsed;
    public float Elapsed => elapsed;
    public float StoppedElapsed { get; private set; }

    private void Start() => origin = ship.position;
    private void Update()
    {
        if (!emitter.emitting) StoppedElapsed += Time.deltaTime;
        if (!move) return;
        elapsed += Time.deltaTime;
        ship.position = origin + new Vector3(Mathf.Sin(elapsed * 1.7f) * .7f, Mathf.Sin(elapsed * .8f) * .15f);
    }
    [ContextMenu("Stop Emission, Keep Particles")]
    public void StopEmission()
    {
        move = false;
        emitter.clearOnStop = false;
        emitter.emitting = false;
    }
}
