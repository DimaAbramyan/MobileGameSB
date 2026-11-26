using UnityEngine;
using Zenject;
using Game.Infrastructure.Analytics;


public class ProjectManagerInstaller : MonoInstaller
{
    [SerializeField] private AudioDatabase audioDatabase;
    [SerializeField] private LevelCatalog levelCatalog;
    [SerializeField] private HullCatalog hullCatalog;
    [SerializeField] private WeaponCatalog weaponCatalog;
    [SerializeField] private ResourceCatalog resourceCatalog;
    [SerializeField] private AudioServiceHost audioHostPrefab;
    [SerializeField] private AudioVolumeSettings audioVolumeSettings = new();
    [SerializeField] private BattleMusicCatalog battleMusicCatalog;
    [SerializeField] private AnalyticsConfiguration analyticsConfiguration = new();
    [SerializeField] private InfiniteModeConfig infiniteModeConfig;
    [SerializeField] private CosmeticCatalog cosmeticCatalog;

    public override void InstallBindings()
    {
        Container.Bind<GameSettings>()
                 .AsSingle();

        Container.Bind<TeamSave>()
                 .AsSingle();

        Container.Bind<LevelCatalog>()
                 .FromInstance(levelCatalog)
                 .AsSingle();

        Container.Bind<HullCatalog>()
                 .FromInstance(hullCatalog)
                 .AsSingle();

        Container.Bind<WeaponCatalog>()
                 .FromInstance(weaponCatalog)
                 .AsSingle();

        Container.Bind<ResourceCatalog>()
                 .FromInstance(resourceCatalog)
                 .AsSingle();

        Container.Bind<ContentCatalogService>()
                 .AsSingle();

        Container.Bind<LevelProgressService>()
                 .AsSingle();

        Container.Bind<PlayerResourceWallet>()
                 .AsSingle();

        Container.Bind<FragmentRewardService>().AsSingle();
        if (cosmeticCatalog != null)
        {
            Container.Bind<CosmeticCatalog>().FromInstance(cosmeticCatalog).AsSingle();
            Container.Bind<CosmeticService>().AsSingle();
        }

        Container.Bind<ContentProgressService>()
                 .AsSingle();

        Container.Bind<SaveManager>()
                 .AsSingle();

        Container.Bind<SaveLifecycleHost>()
                 .FromNewComponentOn(gameObject)
                 .AsSingle()
                 .NonLazy();

        Container.Bind<TeamSelectionService>()
                 .AsSingle();

        if (infiniteModeConfig != null)
        {
            Container.Bind<InfiniteModeConfig>().FromInstance(infiniteModeConfig).AsSingle();
            Container.Bind<IInfiniteLevelGenerator>().To<TemplateInfiniteLevelGenerator>().AsSingle();
            Container.Bind<IInfiniteWaveSource>().To<TemplateInfiniteWaveSource>().AsSingle();
            Container.Bind<InfiniteRunService>().AsSingle();
            Container.BindInterfacesAndSelfTo<RunBuffManager>().AsSingle();
            Container.Bind<InfiniteEntryService>().AsSingle().NonLazy();
        }
        Container.BindInterfacesAndSelfTo<WaveCheckpointService>().AsSingle();

        Container.Bind<BattleLaunchService>()
                 .AsSingle();

        Container.BindInterfacesTo<UnityLocalizationService>()
                 .AsSingle();

#if UNITY_EDITOR || INCLUDE_TUTORIAL
        Game.Tutorial.TutorialFeature.Install(Container);
#endif

        analyticsConfiguration ??= new AnalyticsConfiguration();
        Container.Bind<AnalyticsConfiguration>().FromInstance(analyticsConfiguration).AsSingle();
        Container.Bind<IUnityAnalyticsBackend>().To<UnityAnalyticsBackend>().AsSingle();
        Container.BindInterfacesTo<UnityAnalyticsService>().AsSingle().NonLazy();
        Container.BindInterfacesAndSelfTo<GameplayAnalytics>().AsSingle();

        GameObject[] ships = Resources.LoadAll<GameObject>("UI/Ships");
        GameObject[] weapons = Resources.LoadAll<GameObject>("UI/Weapons");
        Container.Bind<PrefabFactory>()
                 .AsSingle()
                 .WithArguments(ships, weapons);

        Container.Bind<AudioDatabase>()
                 .FromInstance(audioDatabase)
                 .AsSingle();

        audioVolumeSettings ??= new AudioVolumeSettings();
        // Project composition loads this catalog once, before gameplay.
        var battleMusic = battleMusicCatalog != null ? battleMusicCatalog : BattleMusicCatalog.LoadConfigured();
        if (battleMusic != null) Container.Bind<BattleMusicCatalog>().FromInstance(battleMusic).AsSingle();
        audioVolumeSettings.Validate();
        Container.Bind<AudioVolumeSettings>()
                 .FromInstance(audioVolumeSettings)
                 .AsSingle();
        Container.BindInterfacesAndSelfTo<AudioVolumeService>()
                 .AsSingle()
                 .NonLazy();

        if (audioHostPrefab != null)
        {
            Container.Bind<AudioServiceHost>()
                     .FromComponentInNewPrefab(audioHostPrefab)
                     .AsSingle()
                     .NonLazy();
        }

        Container.Bind<SoundManager>()
                 .AsSingle()
                 .NonLazy();

    }

    private void OnValidate()
    {
        audioVolumeSettings ??= new AudioVolumeSettings();
        audioVolumeSettings.Validate();
    }
}
