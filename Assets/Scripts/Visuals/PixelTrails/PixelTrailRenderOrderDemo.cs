using System.Collections;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

/// <summary>Isolated visual fixture: actual GO sprites, actual Entities Graphics bullets and laser.</summary>
public sealed class PixelTrailRenderOrderDemo : MonoBehaviour
{
    public EnemyBullet bulletPrefab;
    public PixelTrailProfile trailProfile;
    public Camera testCamera;
    public bool Ready { get; private set; }
    public PixelTrailSystem Trail { get; private set; }
    private EnemyProjectileEcsSpawner spawner;
    private PixelTrailProfile runtimeProfile;
    private Material runtimeMaterial;
    private float originalScale;
    public static Vector3 SamplePosition(int index) => new Vector3(-2.1f + index * 1.4f, 0, 0);

    private IEnumerator Start()
    {
        originalScale = Time.timeScale;
        for (int i = 0; i < 120 && World.DefaultGameObjectInjectionWorld == null; i++) yield return null;
        if (World.DefaultGameObjectInjectionWorld == null) { Debug.LogError("Render order verification needs the real Entities Graphics world."); yield break; }
        // Isolated scene only: freeze simulation while real presentation/Entities Graphics keeps rendering.
        Time.timeScale = 0;
        runtimeProfile = Instantiate(trailProfile); runtimeProfile.name = "Render order stress fixture";
        runtimeMaterial = new Material(trailProfile.material) { renderQueue = 4800 };
        runtimeProfile.material = runtimeMaterial; runtimeProfile.sortingOrder = 30000;
        runtimeProfile.lifetime = 10000; runtimeProfile.motionMode = PixelTrailMotionMode.Static;
        runtimeProfile.breakupEnabled = runtimeProfile.spatialNoiseEnabled = false;
        runtimeProfile.colorMode = PixelTrailColorMode.Legacy; runtimeProfile.fadeMode = PixelTrailFadeMode.Legacy;
        runtimeProfile.worldZ = -2; // Deliberately nearer the camera than the projectiles.
        for (int i = 0; i < 16; i++) runtimeProfile.palette[i] = Color.magenta;
        var host = gameObject.AddComponent<PixelTrailHost>(); Trail = host.GetSystem(runtimeProfile);
        for (int i = 0; i < 4; i++)
        {
            var center = PixelTrailBuffer.ToGrid(SamplePosition(i), runtimeProfile.cellSize);
            for (int x = -8; x < 8; x++) for (int y = -8; y < 8; y++) Trail.Buffer.Stamp(center + new Vector2Int(x,y), 1, 0);
        }
        MakeGameObjectBullet(0, 1); MakeGameObjectBullet(1, .45f);
        spawner = new EnemyProjectileEcsSpawner();
        var requests = new List<EnemyProjectileSpawnRequest>();
        requests.Add(new EnemyProjectileSpawnRequest(bulletPrefab, SamplePosition(2), Vector3.down, 1, .01f,
            EnemyProjectileSpeedBehavior.Customized, 0, null, EnemyProjectileSizeBehavior.Default, 0, 1, null, 1,
            overwritesCharacteristic:true, characteristic:EnemyProjectileCharacteristic.Normal, baseSize:1));
        var shooting = new EnemyShootingSettings();
        // Serialized editor configuration is supplied by the scene; runtime uses the same settings as enemies.
        shooting.SetProjectileType(EnemyProjectileType.Laser);
        var laser = LaserSettings;
        requests.Add(new EnemyProjectileSpawnRequest(bulletPrefab, SamplePosition(3) + Vector3.up * .8f, Vector3.down, 1, .01f,
            EnemyProjectileSpeedBehavior.None, 0, null, EnemyProjectileSizeBehavior.Default, 0, 1, null, 1,
            overwritesCharacteristic:true, characteristic:EnemyProjectileCharacteristic.Normal, laser:laser,
            laserOrigin:new EnemyLaserOrigin(null,Vector3.zero,shooting.EmissionOrigin,testCamera)));
        if (!spawner.TrySpawnBatch(requests)) { Debug.LogError("Real ECS projectile fixture failed to spawn."); yield break; }
        spawner.UpdateLasers((float)World.DefaultGameObjectInjectionWorld.Time.ElapsedTime + .2f, testCamera);
        Ready = true;
    }
    [SerializeField] private EnemyLaserSettings laserSettings = new();
    public EnemyLaserSettings LaserSettings => laserSettings;
    private void MakeGameObjectBullet(int index, float alpha)
    {
        var instance = Instantiate(bulletPrefab, SamplePosition(index), Quaternion.identity, transform);
        foreach (var behaviour in instance.GetComponentsInChildren<MonoBehaviour>()) behaviour.enabled = false;
        foreach (var collider in instance.GetComponentsInChildren<Collider2D>()) collider.enabled = false;
        var renderer = instance.GetComponent<EnemyProjectileAuthoring>().VisualRenderer;
        instance.transform.localScale = Vector3.one * (.4f / renderer.sprite.bounds.size.y);
        var color = renderer.color; color.a = alpha; renderer.color = color;
    }
    private void OnDestroy()
    {
        spawner?.Dispose();
        if (runtimeProfile != null) Destroy(runtimeProfile);
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
        Time.timeScale = originalScale;
    }
}
