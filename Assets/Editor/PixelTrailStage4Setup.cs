using UnityEditor;
using UnityEngine;

public static class PixelTrailStage4Setup
{
    [MenuItem("Tools/Pixel Trails/Create Stage 4 Profiles")]
    public static void CreateProfiles()
    {
        PixelTrailSetup.CreateStage3Profiles();
        foreach (string name in new[] { "PixelTrailBreakup", "PixelTrailDither", "PixelTrailVortex" })
        {
            string path = PixelTrailSetup.Folder + "/" + name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(path) != null) continue;
            var p = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PixelTrailProfile>(PixelTrailSetup.Folder + "/PixelTrailDense.asset"));
            p.name = name;
            p.lifetime = 1.5f;
            p.width = 7;
            p.maxWidth = 16;
            p.widthOverLifetime = AnimationCurve.Linear(0, 1, 1, 1.5f);
            p.widthDistribution = PixelTrailWidthDistribution.Uniform;
            p.emissionRate = 1000;
            p.densityMode = PixelTrailDensityMode.Constant;
            p.emissionDensity = 1;
            p.motionMode = PixelTrailMotionMode.Directional;
            p.speed = 1.8f;
            p.speedOverLifetime = AnimationCurve.Linear(0, 1, 1, .75f);
            p.breakupEnabled = name != "PixelTrailDither";
            p.breakupStart = .48f;
            p.breakupDuration = .25f;
            p.breakupSpeedMin = .22f;
            p.breakupSpeedMax = .6f;
            p.breakupEdgeBias = .85f;
            p.fadeMode = name == "PixelTrailDither" ? PixelTrailFadeMode.Bayer8x8 : PixelTrailFadeMode.RandomDither;
            p.fadeStart = name == "PixelTrailDither" ? .18f : .55f;
            p.fadeEnd = 1;
            p.colorMode = PixelTrailColorMode.PaletteIndexCurve;
            p.paletteIndexOverLifetime = new AnimationCurve(new Keyframe(0, 0), new Keyframe(.2f, 2),
                new Keyframe(.5f, 6), new Keyframe(.8f, 10), new Keyframe(1, 15));
            // All quads in dither modes are opaque; only the stable visibility mask removes them.
            Color[] stops = name == "PixelTrailVortex"
                ? new[] { Color.white, new Color(.65f,.4f,1), new Color(.3f,.12f,.8f), new Color(.09f,.025f,.25f) }
                : name == "PixelTrailDither"
                    ? new[] { Color.white, new Color(1,.8f,.2f), new Color(1,.28f,.04f), new Color(.3f,.025f,.01f) }
                    : new[] { Color.white, new Color(.2f,.85f,1), new Color(.04f,.35f,.9f), new Color(.015f,.06f,.24f) };
            for(int i=0;i<16;i++) p.palette[i]=Color.Lerp(stops[Mathf.Min(i/5,2)],stops[Mathf.Min(i/5+1,3)],(i%5)/5f);
            p.palette[15]=stops[3]; // Palette authoring only; runtime never interpolates RGB.
            if(name=="PixelTrailDither")
            {
                p.width=9;
                p.widthOverLifetime=AnimationCurve.Linear(0,1,1,1);
            }
            if(name=="PixelTrailVortex")
            {
                p.motionMode |= PixelTrailMotionMode.Turbulence;
                p.turbulenceStrength=.1f;
                p.turbulenceFrequency=.8f;
                p.turbulenceSpeed=.6f;
                p.spatialNoiseEnabled=true;
                p.noiseScale=.9f;
                p.noiseStrength=.8f;
                p.noiseEvolutionSpeed=.45f;
                p.breakupSpeedMax=.38f;
            }
            AssetDatabase.CreateAsset(p,path);
        }
        AssetDatabase.SaveAssets();
    }
}
