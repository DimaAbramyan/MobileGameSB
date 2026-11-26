#if UNITY_EDITOR || ANDROID_PERFORMANCE_SUITE
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Unity.Profiling;
using Object = UnityEngine.Object;
namespace Game.Performance
{
    // Extends the existing isolated suite; never loads a menu, profile, SceneContext or ProjectContext.
    public sealed class PerformanceVisualWorkload : IDisposable
    {
        static readonly bool AllocationCounterAvailable = CheckAllocationCounter();
        static bool CheckAllocationCounter()
        {
            long before=GC.GetAllocatedBytesForCurrentThread();var probe=new byte[4096];GC.KeepAlive(probe);
            return GC.GetAllocatedBytesForCurrentThread()-before>=4096;
        }
        static readonly ProfilerMarker ToggleMarker = new("PerformanceSuite.UiToggle");
        readonly PerformanceSuiteConfig config;
        readonly PerformanceCase scenario;
        readonly GameObject root;
        readonly List<PixelTrailHost> hosts = new();
        readonly List<PixelTrailEmitter> emitters = new();
        readonly List<Renderer> surfaceRenderers = new();
        readonly List<Material> materials = new();
        readonly List<PixelTrailSystem> activeSystems = new();
        readonly List<double> trailCpu = new(6000), trailMesh = new(6000), trailGc = new(6000), toggleCpu = new(1000), toggleGc = new(1000);
        readonly RectTransform[] catalogs = new RectTransform[4];
        ScrollRect scroll;
        StatBlocksView stats;
        int selected, colorChanges, peakGroups, peakParticles, peakMaterials, peakRows;
        float nextChange;
        double lastToggleMs;
        long lastToggleBytes;
        bool disposed, sharedBaked;
        public static bool Required(PerformanceCase c) => c.workload == PerformanceWorkload.Trails || c.workload == PerformanceWorkload.SurfaceMatte
            || c.workload == PerformanceWorkload.SurfaceMixed || c.workload == PerformanceWorkload.SurfaceShared || c.workload == PerformanceWorkload.CatalogUi
            || c.workload == PerformanceWorkload.Soak && (c.visualShips > 0 || c.trailEmitters > 0);
        public PerformanceVisualWorkload(PerformanceSuiteConfig config, PerformanceCase scenario, Transform parent)
        {
            this.config=config; this.scenario=scenario;
            int capacity=Math.Min(config.maximumSamples,Math.Max(6000,(int)((scenario.measurementSeconds+1)*600)));
            trailCpu.Capacity=trailMesh.Capacity=trailGc.Capacity=capacity;
            toggleCpu.Capacity=toggleGc.Capacity=Math.Max(1000,(int)(scenario.measurementSeconds*7+128));
            activeSystems.Capacity=Math.Max(16,scenario.trailEmitters*4);
            root=new GameObject("[Performance Visuals]"); root.transform.SetParent(parent,false); root.SetActive(false);
            try
            {
                if(scenario.visualShips>0) CreateShips();
                if(scenario.trailEmitters>0) CreateTrails();
                if(scenario.workload==PerformanceWorkload.CatalogUi || scenario.workload==PerformanceWorkload.Soak) CreateCatalogs();
                root.SetActive(true);
            }
            catch {Dispose();throw;}
        }
        void CreateShips()
        {
            if(config.auditHull==null||config.auditWeapon==null)throw new InvalidOperationException("Assign real hull/weapon audit fixtures.");
            string[] effects={"holographic","pearlescent","emissive"};
            for(int i=0;i<scenario.visualShips;i++)
            {
                var model=Object.Instantiate(config.auditHull.Prefab,root.transform);
                model.name="Surface audit "+i;
                model.transform.position=new Vector3((i%6-2.5f)*.8f,(i/6-1.5f)*1.5f,0);
                model.transform.localScale=Vector3.one*.6f;
                for(int side=-1;side<=1;side+=2)
                {
                    var weapon=Object.Instantiate(config.auditWeapon.Prefab,model.transform);
                    weapon.transform.localPosition=new Vector3(side*.16f,0,0);
                    foreach(var behaviour in weapon.GetComponentsInChildren<MonoBehaviour>(true))
                        if(!(behaviour is ShipColorMaterialApplier))behaviour.enabled=false;
                    foreach(var collider in weapon.GetComponentsInChildren<Collider2D>(true))collider.enabled=false;
                    ShipColorMaterialApplier.ForShip(weapon);
                }
                var applier=ShipColorMaterialApplier.ForShip(model);
                applier.Apply(new ShipColorPalette{primary=Color.cyan,secondary=Color.blue,accent=Color.magenta});
                applier.ApplySurface(config.auditHull.surfaceCatalog,new ShipSurfaceSettings{materialId=scenario.workload==PerformanceWorkload.SurfaceMatte?"matte":effects[i%3],effectColor=new Color(.65f,.3f,1)});
                applier.ApplyPattern(config.auditHull.patternCatalog,new ShipPatternSettings{patternId=scenario.workload==PerformanceWorkload.SurfaceMatte?"none":"circuit",color=new Color(1,.65f,.15f)});
                foreach(var renderer in model.GetComponentsInChildren<SpriteRenderer>(true)){renderer.gameObject.layer=0;surfaceRenderers.Add(renderer);}
            }
        }
        void CreateTrails()
        {
            if(config.auditTrailProfiles==null||config.auditTrailProfiles.Length==0)throw new InvalidOperationException("Assign real trail profiles.");
            for(int i=0;i<scenario.trailEmitters;i++)
            {
                var owner=new GameObject("Trail audit host "+i);owner.transform.SetParent(root.transform,false);
                var host=owner.AddComponent<PixelTrailHost>(); hosts.Add(host);
                var source=new GameObject("Trail audit emitter "+i);source.transform.SetParent(root.transform,false);
                var emitter=source.AddComponent<PixelTrailEmitter>();emitter.seedOffset=scenario.seed+i;emitter.sustainWhileStationary=true;
                emitter.intensityMultiplier=scenario.maximumTrailDensity?8:1;emitters.Add(emitter);
            }
            BindTrails(0);
        }
        void BindTrails(int change)
        {
            for(int i=0;i<emitters.Count;i++)
            {
                var profile=config.auditTrailProfiles[(i+change)%config.auditTrailProfiles.Length];
                var system=hosts[i].GetSystemWithColor(profile,Color.HSVToRGB(((i*31+change*17)%360)/360f,.8f,1));
                JsonUtility.FromJsonOverwrite("{\"diagnosticsEnabled\":true}",system);
                emitters[i].BindSystem(system,null);
                if(!activeSystems.Contains(system))activeSystems.Add(system);
            }
        }
        static RectTransform Rect(string name,Transform parent)
        {var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return (RectTransform)go.transform;}
        static void Stretch(RectTransform rect,Vector2 min,Vector2 max)
        {rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;}
        void CreateCatalogs()
        {
            if(config.auditCardPrefab==null||config.auditCardStyle==null||config.auditStatPanel==null||config.auditStatMeta==null||config.auditHull==null)
                throw new InvalidOperationException("Assign original catalog/stat UI audit fixtures.");
            var canvas=Rect("Audit Canvas",root.transform);canvas.gameObject.AddComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.gameObject.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1284,2778);
            var pane=Rect("Original card scroll",canvas);Stretch(pane,Vector2.zero,new Vector2(1,.5f));scroll=pane.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;
            var viewport=Rect("Viewport",pane);Stretch(viewport,Vector2.zero,Vector2.one);viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
            for(int c=0;c<catalogs.Length;c++)
            {
                var content=Rect("Catalog "+c,viewport);catalogs[c]=content;content.pivot=new Vector2(0,1);content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.sizeDelta=Vector2.zero;
                var grid=content.gameObject.AddComponent<GridLayoutGroup>();grid.cellSize=new Vector2(428,428);grid.constraint=GridLayoutGroup.Constraint.Flexible;
                var fitter=content.gameObject.AddComponent<ContentSizeFitter>();fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
                for(int i=0;i<scenario.catalogCards;i++)
                {
                    var card=Object.Instantiate(config.auditCardPrefab,content);card.SetColorStyle(config.auditCardStyle);
                    card.SetShip("Audit item "+i,config.auditHull.Icon);card.SetAvailability(true);card.SetInteractable(true);card.SetSelected(i==0);
                }
                content.gameObject.SetActive(c==0);
            }
            scroll.content=catalogs[0];
            var statObject=Object.Instantiate(config.auditStatPanel,canvas);stats=statObject.GetComponent<StatBlocksView>();
            Stretch((RectTransform)statObject.transform,new Vector2(0,.5f),new Vector2(.5f,1));
            stats.Show(config.auditStatMeta);
            if(stats.CellCount==0)throw new InvalidOperationException("UI fixture contains no configured stat cells.");
        }
        // Test-only bounded material variants. Never installs a material cache in gameplay.
        void BakeSharedVariants()
        {
            var variants=new Dictionary<string,Material>();var block=new MaterialPropertyBlock();
            foreach(var renderer in surfaceRenderers)
            {
                var original=renderer.sharedMaterial;if(original==null)continue;renderer.GetPropertyBlock(block);
                var key=new StringBuilder(original.GetInstanceID().ToString());
                for(int i=0;i<original.shader.GetPropertyCount();i++)
                {
                    string name=original.shader.GetPropertyName(i);int id=Shader.PropertyToID(name);if(!block.HasProperty(id))continue;
                    key.Append('|').Append(name);
                    switch(original.shader.GetPropertyType(i))
                    {
                        case ShaderPropertyType.Texture:key.Append(block.GetTexture(id)?.GetInstanceID()??0);break;
                        case ShaderPropertyType.Color:key.Append(block.GetColor(id).ToString("R"));break;
                        case ShaderPropertyType.Vector:key.Append(block.GetVector(id).ToString("R"));break;
                        default:key.Append(block.GetFloat(id).ToString("R",System.Globalization.CultureInfo.InvariantCulture));break;
                    }
                }
                string text=key.ToString();
                if(!variants.TryGetValue(text,out var material))
                {
                    material=new Material(original){name="Audit bounded material variant"};variants.Add(text,material);materials.Add(material);
                    for(int i=0;i<original.shader.GetPropertyCount();i++)
                    {
                        int id=Shader.PropertyToID(original.shader.GetPropertyName(i));if(!block.HasProperty(id))continue;
                        switch(original.shader.GetPropertyType(i))
                        {
                            case ShaderPropertyType.Texture:material.SetTexture(id,block.GetTexture(id));break;
                            case ShaderPropertyType.Color:material.SetColor(id,block.GetColor(id));break;
                            case ShaderPropertyType.Vector:material.SetVector(id,block.GetVector(id));break;
                            default:material.SetFloat(id,block.GetFloat(id));break;
                        }
                    }
                }
                renderer.sharedMaterial=material;renderer.SetPropertyBlock(null);
            }
            sharedBaked=true;peakMaterials=materials.Count;
        }
        public void Tick()
        {
            if(disposed)return;
            if(scenario.workload==PerformanceWorkload.SurfaceShared&&!sharedBaked)BakeSharedVariants();
            for(int i=0;i<emitters.Count;i++)emitters[i].transform.position=new Vector3(Mathf.Sin(Time.time*1.3f+i)*1.5f,Mathf.Cos(Time.time*.7f+i)*2f,0);
            lastToggleMs=0;lastToggleBytes=0;
            if(Time.time>=nextChange)
            {
                nextChange=Time.time+.15f;
                if(scenario.changeTrailStyleAndColor){colorChanges++;BindTrails(colorChanges);}
                if(scroll!=null)
                {
                    using var marker=ToggleMarker.Auto();long bytes=GC.GetAllocatedBytesForCurrentThread();long clock=System.Diagnostics.Stopwatch.GetTimestamp();
                    catalogs[selected].gameObject.SetActive(false);selected=(selected+1)%catalogs.Length;catalogs[selected].gameObject.SetActive(true);scroll.content=catalogs[selected];
                    stats.gameObject.SetActive(false);stats.gameObject.SetActive(true);
                    lastToggleBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;lastToggleMs=(System.Diagnostics.Stopwatch.GetTimestamp()-clock)*1000d/System.Diagnostics.Stopwatch.Frequency;
                }
            }
            if(scroll!=null)scroll.verticalNormalizedPosition=Mathf.PingPong(Time.time*.6f,1);
        }
        public void BeginMeasurement(){trailCpu.Clear();trailMesh.Clear();trailGc.Clear();toggleCpu.Clear();toggleGc.Clear();}
        public void Sample()
        {
            double cpu=0,mesh=0,gc=0;int groups=0,particles=0;
            foreach(var host in hosts)groups+=host.SystemCount;
            activeSystems.RemoveAll(system=>system==null);
            foreach(var system in activeSystems){if(system==null)continue;var m=system.Metrics;cpu+=m.TotalCpuMilliseconds;mesh+=m.MeshBuildMilliseconds;gc+=m.ManagedAllocatedBytes;particles+=system.Buffer?.Count??0;}
            peakGroups=Math.Max(peakGroups,groups);peakParticles=Math.Max(peakParticles,particles);
            if(emitters.Count>0){trailCpu.Add(cpu);trailMesh.Add(mesh);trailGc.Add(gc);}
            if(lastToggleMs>0){toggleCpu.Add(lastToggleMs);toggleGc.Add(lastToggleBytes);}
            if(stats!=null)peakRows=Math.Max(peakRows,stats.CellCount);
        }
        public bool ResourcesReleased
        {
            get
            {
                if(root!=null)return false;
                foreach(var system in activeSystems)if(system!=null)return false;
                foreach(var material in materials)if(material!=null)return false;
                return true;
            }
        }
        public void Finish(PerformanceRepeat result)
        {
            if(emitters.Count>0 && peakParticles==0){result.status="failed";result.anomalies.Add("No real PixelTrail particle activity observed.");}
            Add(result,"PixelTrail CPU","ms",trailCpu);Add(result,"PixelTrail Mesh CPU","ms",trailMesh);Add(result,"PixelTrail Steady GC","Bytes",trailGc);
            Add(result,"UI Toggle CPU","ms",toggleCpu);Add(result,"UI Toggle GC","Bytes",toggleGc);
            result.anomalies.Add($"Audit diagnostics: peak trail groups={peakGroups}; peak logical particles={peakParticles}; color/style changes={colorChanges}; shared test materials={peakMaterials}; stat cells={peakRows}. No player save files initialized.");
        }
        static void Add(PerformanceRepeat r,string name,string unit,List<double> values)
        {
            if(values.Count==0)return;
            bool available=unit!="Bytes" || AllocationCounterAvailable;
            r.metrics.Add(new PerformanceMetric{name=name,unit=unit,available=available,source="Isolated visual workload; PixelTrail previous LateUpdate metrics; UI toggle scope excludes setup/result serialization",
                unavailableReason=available?"":"Current-thread GC API failed a known 4096-byte allocation probe; zero is not a measurement.",
                distribution=available?PerformanceDistribution.Calculate(values):new PerformanceDistribution()});
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            if(root!=null){root.SetActive(false);if(Application.isPlaying)Object.Destroy(root);else Object.DestroyImmediate(root);}
            foreach(var m in materials)if(Application.isPlaying)Object.Destroy(m);else Object.DestroyImmediate(m);
            hosts.Clear();emitters.Clear();
        }
    }
}
#endif
