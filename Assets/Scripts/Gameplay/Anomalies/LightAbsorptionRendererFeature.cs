using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class LightAbsorptionRendererFeature : ScriptableRendererFeature
{
    [SerializeField] private Shader shader;
    private Material material;
    private MaskPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = new MaskPass(material) { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material != null && LightAbsorptionView.TryGetFrame(renderingData.cameraData.camera, out var frame))
        {
            pass.Frame = frame;
            renderer.EnqueuePass(pass);
        }
    }

    protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

    private sealed class MaskPass : ScriptableRenderPass
    {
        private const string Name = "Infinite Light Absorption";
        private static readonly int BoundsId = Shader.PropertyToID("_MaskBounds");
        private static readonly int OriginId = Shader.PropertyToID("_MaskOrigin");
        private static readonly int ConesId = Shader.PropertyToID("_MaskCones");
        private static readonly int ShapeId = Shader.PropertyToID("_MaskShape");
        private static readonly int FeatherId = Shader.PropertyToID("_MaskFeather");
        private readonly Material material;
        private readonly MaterialPropertyBlock properties = new();
        public LightAbsorptionFrame Frame;

        private sealed class PassData
        {
            public LightAbsorptionFrame Frame;
            public Material Material;
            public MaterialPropertyBlock Properties;
        }

        public MaskPass(Material material)
        {
            this.material = material;
            profilingSampler = new ProfilingSampler(Name);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var color = frameData.Get<UniversalResourceData>().activeColorTexture;
            if (!color.IsValid()) return;
            using var builder = graph.AddRasterRenderPass<PassData>(Name, out var data, profilingSampler);
            data.Frame = Frame;
            data.Material = material;
            data.Properties = properties;
            // Hardware blending preserves the destination. No sampled camera color or intermediate texture.
            builder.SetRenderAttachment(color, 0, AccessFlags.Write);
            builder.SetRenderFunc(static (PassData item, RasterGraphContext context) =>
            {
                SetProperties(item.Properties, item.Frame);
                context.cmd.DrawProcedural(Matrix4x4.identity, item.Material, 0,
                    MeshTopology.Triangles, 6, 1, item.Properties);
            });
        }

        private static void SetProperties(MaterialPropertyBlock block, in LightAbsorptionFrame frame)
        {
            block.SetVector(BoundsId, frame.Bounds);
            block.SetVector(OriginId, frame.Origin);
            block.SetVector(ConesId, frame.Cones);
            block.SetVector(ShapeId, frame.Shape);
            block.SetFloat(FeatherId, frame.Feather);
        }

#if URP_COMPATIBILITY_MODE
        [System.Obsolete("Use Render Graph where available.")]
        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, profilingSampler))
            {
                SetProperties(properties, Frame);
                cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 6, 1, properties);
            }
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
#endif
    }
}
