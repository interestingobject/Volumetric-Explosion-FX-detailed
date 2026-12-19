using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using VolumetricExplosionFX.Core;
namespace VolumetricExplosionFX.Rendering
{
    internal sealed class VolumeAssets : IDisposable
    {
        internal Material Material, FlareMaterial, DistortMaterial, CompositeMaterial;
        internal Material CloudProbeMaterial;   // 1.1: grabs the image before EVE's clouds (LowResVolumes)
        internal Material NukeShadow;           // 1.1: the nuclear cloud's shadow, laid from the scene's depth
        // The same volume shader compiled with VEFX_SIM: 1.1 fireballs from the baked simulation (null when not loaded).
        internal Material SimMaterial;   // 1.1 variant: simulated fireball (VEFX_SIM)
        internal Material SmokeFire, SmokeCloud, Scorch, TrailMaterial, TrailGlow, Flame, Shadow, GroundWave;
        internal Material FireMaterial;
        internal Material NukeMaterial;   // 1.1: the nuclear cloud's own renderer (NukeVolume)
        internal Material NukeGlareMaterial;   // 1.1: the glare of a nuclear fireball, anchored in the world (NukeGlare)
        internal Material SplashMaterial;   // 1.1: a water impact's splash as a volume (SplashVolume)
        internal Shader Fragment;
        internal Mesh Cube, Quad;
        internal Shader Particle, Debris;
        Shader ownedShader, ownedFlare, ownedDistort, ownedSmoke, ownedScorch, ownedShadow, ownedWave, ownedTrail, ownedFlame, ownedFire, ownedComposite, ownedNuke, ownedGlare, ownedProbe, ownedNukeShadow, ownedSplash;
        Texture2D smokeA, smokeB;
        Texture3D noise;
        Texture3D[] simRuns;
        Texture2D blueNoise;
        internal Texture3D Noise { get { return noise; } }
        internal string Status="disabled";
        // The bundle beside this DLL (Plugins/../Assets) first: a mod copied one folder too deep (GameData/GameData/...)
        // still loads its DLL, and looking only under the game's GameData left it with the plain particles.
        static string BundlePath(string platform)
        {
            string file="vefx-"+platform+".unity3d";
            try
            {
                string plugins=Path.GetDirectoryName(typeof(VolumeAssets).Assembly.Location);
                string beside=Path.Combine(Path.Combine(Path.GetDirectoryName(plugins),"Assets"),file);
                if(File.Exists(beside)) return beside;
            }
            catch(Exception) { }
            string usual=Path.Combine(KSPUtil.ApplicationRootPath,"GameData/VolumetricExplosionFX/Assets/"+file);
            return File.Exists(usual)?usual:null;
        }
        // The memory saver keeps the first ground and air runs and both types of nuclear burst.
        internal VolumeAssets(bool volumetric,bool saveMemory,int detailLevel)
        {
            GraphicsDeviceType api=SystemInfo.graphicsDeviceType;
            if(api!=GraphicsDeviceType.Direct3D11 && api!=GraphicsDeviceType.OpenGLCore && api!=GraphicsDeviceType.Metal)
            { Status="unsupported API; particles";return; }
            string platform=Application.platform==RuntimePlatform.WindowsPlayer?"windows":
                Application.platform==RuntimePlatform.OSXPlayer?"mac":null;
            if(platform==null) { Status="unsupported platform; particles";return; }
            string path=BundlePath(platform);
            if(path==null) { Status="missing "+platform+" bundle; particles";return; }
            AssetBundle bundle=null;
            try
            {
                bundle=AssetBundle.LoadFromFile(path);
                if(bundle==null) { Status="bundle load failed; particles";return; }
                Particle=Supported(bundle,"Assets/Shaders/Particle.shader");
                Debris=Supported(bundle,"Assets/Shaders/Debris.shader");
                noise=bundle.LoadAsset<Texture3D>("Assets/Noise/VefxNoise3D.asset");
                LoadResidue(bundle);
                string extras=(SmokeFire!=null?" + lit smoke":"")+(Fragment!=null?" + part fragments":"")+(Scorch!=null?" + scorch":"")+(GroundWave!=null?" + ground wave":"")+(TrailMaterial!=null?" + smoke trails":"")+(Flame!=null?" + flames":"");
                if(!volumetric) { Warmup(); Status="volumes disabled; particles"+(Particle!=null?" (original sprites)":"")+extras;return; }
                Shader shader=bundle.LoadAsset<Shader>("Assets/Shaders/HeroVolume.shader");
                if(shader==null||!shader.isSupported) { Status="unsupported volume shader; particles"+extras;return; }
                if(noise==null) { Status="noise texture missing; particles"+extras;return; }
                Material=new Material(shader);
                Material.SetTexture("_NoiseTex",noise);
                int loadedLevel=LoadSimulations(bundle,path,detailLevel,saveMemory);
                VolumeEvolution.UseSim=loadedLevel>0;
                if(VolumeEvolution.UseSim)
                {
                    FireSim.SelectDetail(loadedLevel);
                    FireSim.GroundLoaded=saveMemory?1:4;
                    FireSim.AirLoaded=saveMemory?1:2;
                    FireSim.NukeHave[0]=FireSim.NukeHave[2]=true;
                    FireSim.NukeHave[1]=!saveMemory;
                    if(Shadow!=null) FireSimBindings.Bind(Shadow,simRuns,loadedLevel,true);
                }
                blueNoise=bundle.LoadAsset<Texture2D>("Assets/Noise/VefxBlueNoise.asset");
                if(blueNoise!=null) Material.SetTexture("_BlueNoise",blueNoise);
                if(VolumeEvolution.UseSim)
                {
                    SimMaterial=new Material(Material);
                    SimMaterial.EnableKeyword("VEFX_SIM");
                    FireSimBindings.Bind(SimMaterial,simRuns,loadedLevel);
                }
                ownedShader=shader;
                Shader flare=Supported(bundle,"Assets/Shaders/HeroFlare.shader");
                if(flare!=null) { FlareMaterial=new Material(flare); ownedFlare=flare; }
                Shader nukeGlare=Supported(bundle,"Assets/Shaders/NukeGlare.shader");
                if(nukeGlare!=null) { ownedGlare=nukeGlare; NukeGlareMaterial=new Material(nukeGlare); }
                Shader distort=Supported(bundle,"Assets/Shaders/HeatDistortion.shader");
                if(distort!=null) { DistortMaterial=new Material(distort); ownedDistort=distort; }
                Shader composite=Supported(bundle,"Assets/Shaders/Composite.shader");
                if(composite!=null) { CompositeMaterial=new Material(composite); ownedComposite=composite; }
                Shader probe=Supported(bundle,"Assets/Shaders/CloudProbe.shader");
                if(probe!=null) { CloudProbeMaterial=new Material(probe); ownedProbe=probe; }
                Shader nuke=Supported(bundle,"Assets/Shaders/NukeVolume.shader");
                if(nuke!=null)
                {
                    ownedNuke=nuke; NukeMaterial=new Material(nuke); NukeMaterial.SetTexture("_NoiseTex",noise);
                    if(blueNoise!=null) NukeMaterial.SetTexture("_BlueNoise",blueNoise);
                    // (It writes the cloud's opaque front like the simulated fireballs: LowResVolumes keys that on VEFX_SIM.)
                    NukeMaterial.EnableKeyword("VEFX_SIM");
                }
                Shader splash=Supported(bundle,"Assets/Shaders/SplashVolume.shader");
                if(splash!=null)
                {
                    ownedSplash=splash; SplashMaterial=new Material(splash); SplashMaterial.SetTexture("_NoiseTex",noise);
                    if(blueNoise!=null) SplashMaterial.SetTexture("_BlueNoise",blueNoise);
                    SplashMaterial.EnableKeyword("VEFX_SIM");   // (it writes its front too: LowResVolumes keys that on VEFX_SIM)
                }
                Shader fire=Supported(bundle,"Assets/Shaders/FireVolume.shader");
                if(fire!=null)
                {
                    ownedFire=fire; FireMaterial=new Material(fire); FireMaterial.SetTexture("_NoiseTex",noise);
                    if(blueNoise!=null) FireMaterial.SetTexture("_BlueNoise",blueNoise);
                }
                if(FlareMaterial!=null||DistortMaterial!=null)
                {
                    Quad=new Mesh(); Quad.name="Original camera-facing billboard";
                    Quad.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
                    Quad.triangles=new[]{0,1,2,0,2,3};
                    Quad.bounds=new Bounds(Vector3.zero,Vector3.one*8);
                }
                Cube=new Mesh(); Cube.name="Original volume bounds";
                Cube.vertices=new[]{new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),
                    new Vector3(-1,-1,1),new Vector3(1,-1,1),new Vector3(1,1,1),new Vector3(-1,1,1)};
                Cube.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,4,7,0,7,3,1,2,6,1,6,5,0,1,5,0,5,4,3,7,6,3,6,2};
                Cube.RecalculateBounds();
                Warmup();
                Status="shock dome / "+platform+" / "+api+(FlareMaterial!=null?" + glare":" (no glare)")+(DistortMaterial!=null?" + refraction":" (no refraction)")+(FireMaterial!=null?" + 3D fires":"")+(VolumeEvolution.UseSim?" + simulated fireballs (detail "+loadedLevel+", "+FireSim.GroundLoaded+" ground, "+FireSim.AirLoaded+" air shapes)":"")+(NukeMaterial!=null?" + nuclear clouds":"")+(SplashMaterial!=null?" + water splashes":"")+
                    (Particle!=null?" + original sprites":"")+extras+" (runtime visual test required)";
            }
            catch(Exception ex)
            {
                Dispose();Material=null;SimMaterial=null;Cube=null;FlareMaterial=null;NukeGlareMaterial=null;DistortMaterial=null;CompositeMaterial=null;FireMaterial=null;NukeMaterial=null;SplashMaterial=null;Quad=null;Particle=null;Debris=null;
                SmokeFire=null;SmokeCloud=null;Scorch=null;TrailMaterial=null;TrailGlow=null;Flame=null;Fragment=null;blueNoise=null;noise=null;smokeA=null;smokeB=null;Status="bundle load failed; particles";
                Debug.LogWarning("[VEFX] Volume fallback: "+ex.GetType().Name);
            }
            finally { if(bundle!=null) bundle.Unload(!InUse); }
            if(Material==null&&Fragment==null&&Scorch==null&&TrailMaterial==null&&Flame==null&&noise!=null) { UnityEngine.Object.Destroy(noise); noise=null; }
        }
        bool InUse { get { return Material!=null||Particle!=null||Debris!=null||SmokeFire!=null||Fragment!=null||Scorch!=null||TrailMaterial!=null||Flame!=null; } }
        // Load one complete set. A missing or incompatible bundle must never mix different
        // clocks or texture layouts in the same draw. Levels 1 and 2 live in the main bundle.
        int LoadSimulations(AssetBundle main,string path,int requested,bool saveMemory)
        {
            for(int level=requested;level>=1;level--)
            {
                FireSim.Variant[] runs=FireSim.Table(level);
                var textures=new Texture3D[runs.Length];
                AssetBundle familyBundle=null;
                string family=null;
                try
                {
                    for(int i=0;i<runs.Length;i++)
                    {
                        FireSim.Variant run=runs[i];
                        if(!run.Required(saveMemory)) continue;
                        if(level==3&&family!=run.Family)
                        {
                            if(familyBundle!=null)
                            {
                                familyBundle.Unload(false);
                                familyBundle=null;
                            }
                            family=run.Family;
                            string file=Path.GetFileNameWithoutExtension(path)+"-"+family+".unity3d";
                            string next=Path.Combine(Path.GetDirectoryName(path),file);
                            familyBundle=File.Exists(next)?AssetBundle.LoadFromFile(next):null;
                            if(familyBundle==null) throw new IOException("Missing or unreadable "+file);
                        }
                        AssetBundle source=level==3?familyBundle:main;
                        string asset=FireSim.AssetPath(level,run.Name);
                        var tex=source.LoadAsset<Texture3D>(asset);
                        textures[i]=tex;
                        if(tex==null||tex.width!=run.Width(level)||tex.height!=run.Ny||tex.depth!=run.Depth(level))
                            throw new InvalidDataException("Missing or incompatible "+asset);
                        // Only the shader reads these fields after loading. Release the CPU copy per run.
                        if(tex.isReadable) tex.Apply(false,true);
                    }
                    simRuns=textures;
                    return level;
                }
                catch(Exception ex)
                {
                    foreach(Texture3D tex in textures) if(tex!=null) UnityEngine.Object.Destroy(tex);
                    Debug.LogWarning("[VEFX] Skipping explosion detail "+level+": "+ex.Message);
                }
                finally { if(familyBundle!=null) familyBundle.Unload(false); }
            }
            return 0;
        }

        // Prepare the selected shader variants at flight start, before the first explosion.
        void Warmup()
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var variants=new ShaderVariantCollection();
            int added=0;
            foreach(Shader shader in new[]{ownedShader,ownedFlare,ownedDistort,ownedFire,ownedComposite,ownedSmoke,ownedScorch,ownedShadow,ownedWave,ownedTrail,ownedFlame,ownedNuke,ownedGlare,ownedSplash,Fragment,Particle,Debris})
            {
                if(shader==null) continue;
                foreach(PassType pass in new[]{PassType.Normal,PassType.ForwardBase,PassType.ShadowCaster})
                {
                    try { if(variants.Add(new ShaderVariantCollection.ShaderVariant(shader,pass))) added++; }
                    catch(ArgumentException) { } // the shader has no pass of this type
                    Material selected=shader==ownedShader?SimMaterial:shader==ownedShadow?Shadow:null;
                    if(selected!=null)
                    {
                        try { if(variants.Add(new ShaderVariantCollection.ShaderVariant(shader,pass,selected.shaderKeywords))) added++; }
                        catch(ArgumentException) { }
                    }
                }
            }
            try { variants.WarmUp(); }
            catch(Exception ex) { Debug.LogWarning("[VEFX] Shader warm-up skipped: "+ex.GetType().Name); }
            finally { UnityEngine.Object.Destroy(variants); }
            Debug.Log("[VEFX] Shader warm-up: "+added+" programs in "+watch.ElapsedMilliseconds+" ms");
        }
        static Shader Supported(AssetBundle bundle,string asset)
        {
            Shader shader=bundle.LoadAsset<Shader>(asset);
            return shader!=null&&shader.isSupported?shader:null;
        }
        void LoadResidue(AssetBundle bundle)
        {
            Shader smoke=Supported(bundle,"Assets/Shaders/Smoke.shader");
            Texture2D a=bundle.LoadAsset<Texture2D>("Assets/Smoke/VefxSmokeA.asset"), b=bundle.LoadAsset<Texture2D>("Assets/Smoke/VefxSmokeB.asset");
            if(smoke!=null&&a!=null&&b!=null)
            {
                ownedSmoke=smoke; smokeA=a; smokeB=b;
                SmokeFire=SmokeMaterial(smoke,1.3f); SmokeCloud=SmokeMaterial(smoke,0);
            }
            if(noise==null) return;
            Shader fragment=Supported(bundle,"Assets/Shaders/PartFragment.shader");
            if(fragment!=null) Fragment=fragment;
            Shader scorch=Supported(bundle,"Assets/Shaders/Scorch.shader");
            if(scorch!=null) { ownedScorch=scorch; Scorch=new Material(scorch); Scorch.SetTexture("_NoiseTex",noise); }
            Shader nukeShadow=Supported(bundle,"Assets/Shaders/NukeShadow.shader");
            if(nukeShadow!=null) { ownedNukeShadow=nukeShadow; NukeShadow=new Material(nukeShadow); NukeShadow.SetTexture("_NoiseTex",noise); }
            Shader shadow=Supported(bundle,"Assets/Shaders/SmokeShadow.shader");
            if(shadow!=null) { ownedShadow=shadow; Shadow=new Material(shadow); Shadow.SetTexture("_NoiseTex",noise); }
            Shader wave=Supported(bundle,"Assets/Shaders/GroundWave.shader");
            if(wave!=null) { ownedWave=wave; GroundWave=new Material(wave); GroundWave.SetTexture("_NoiseTex",noise); }
            Shader trail=Supported(bundle,"Assets/Shaders/Trail.shader");
            if(trail!=null)
            {
                ownedTrail=trail; TrailMaterial=new Material(trail); TrailMaterial.SetTexture("_NoiseTex",noise);
                TrailGlow=new Material(trail); TrailGlow.SetTexture("_NoiseTex",noise); TrailGlow.SetFloat("_Glow",1);
            }
            Shader flame=Supported(bundle,"Assets/Shaders/Flame.shader");
            if(flame!=null) { ownedFlame=flame; Flame=new Material(flame); Flame.SetTexture("_NoiseTex",noise); }
        }
        Material SmokeMaterial(Shader shader,float emission)
        {
            var m=new Material(shader); m.SetTexture("_SmokeA",smokeA); m.SetTexture("_SmokeB",smokeB); m.SetFloat("_Emission",emission);
            return m;
        }
        public void Dispose()
        {
            if(Material!=null) UnityEngine.Object.Destroy(Material); if(SimMaterial!=null) UnityEngine.Object.Destroy(SimMaterial); if(Cube!=null) UnityEngine.Object.Destroy(Cube);
            if(FlareMaterial!=null) UnityEngine.Object.Destroy(FlareMaterial); if(Quad!=null) UnityEngine.Object.Destroy(Quad);
            if(NukeGlareMaterial!=null) UnityEngine.Object.Destroy(NukeGlareMaterial); if(ownedGlare!=null) UnityEngine.Object.Destroy(ownedGlare);
            if(DistortMaterial!=null) UnityEngine.Object.Destroy(DistortMaterial); if(ownedDistort!=null) UnityEngine.Object.Destroy(ownedDistort);
            if(CompositeMaterial!=null) UnityEngine.Object.Destroy(CompositeMaterial); if(ownedComposite!=null) UnityEngine.Object.Destroy(ownedComposite);
            if(CloudProbeMaterial!=null) UnityEngine.Object.Destroy(CloudProbeMaterial); if(ownedProbe!=null) UnityEngine.Object.Destroy(ownedProbe);
            if(NukeShadow!=null) UnityEngine.Object.Destroy(NukeShadow); if(ownedNukeShadow!=null) UnityEngine.Object.Destroy(ownedNukeShadow);
            if(ownedShader!=null) UnityEngine.Object.Destroy(ownedShader); if(ownedFlare!=null) UnityEngine.Object.Destroy(ownedFlare);
            if(SmokeFire!=null) UnityEngine.Object.Destroy(SmokeFire); if(SmokeCloud!=null) UnityEngine.Object.Destroy(SmokeCloud);
            if(Scorch!=null) UnityEngine.Object.Destroy(Scorch); if(ownedScorch!=null) UnityEngine.Object.Destroy(ownedScorch);
            if(GroundWave!=null) UnityEngine.Object.Destroy(GroundWave); if(ownedWave!=null) UnityEngine.Object.Destroy(ownedWave);
            if(Shadow!=null) UnityEngine.Object.Destroy(Shadow); if(ownedShadow!=null) UnityEngine.Object.Destroy(ownedShadow);
            if(TrailMaterial!=null) UnityEngine.Object.Destroy(TrailMaterial); if(TrailGlow!=null) UnityEngine.Object.Destroy(TrailGlow);
            if(ownedTrail!=null) UnityEngine.Object.Destroy(ownedTrail);
            if(Flame!=null) UnityEngine.Object.Destroy(Flame); if(ownedFlame!=null) UnityEngine.Object.Destroy(ownedFlame);
            if(FireMaterial!=null) UnityEngine.Object.Destroy(FireMaterial); if(ownedFire!=null) UnityEngine.Object.Destroy(ownedFire);
            if(NukeMaterial!=null) UnityEngine.Object.Destroy(NukeMaterial); if(ownedNuke!=null) UnityEngine.Object.Destroy(ownedNuke);
            if(SplashMaterial!=null) UnityEngine.Object.Destroy(SplashMaterial); if(ownedSplash!=null) UnityEngine.Object.Destroy(ownedSplash);
            if(ownedSmoke!=null) UnityEngine.Object.Destroy(ownedSmoke); if(Fragment!=null) UnityEngine.Object.Destroy(Fragment);
            if(smokeA!=null) UnityEngine.Object.Destroy(smokeA); if(smokeB!=null) UnityEngine.Object.Destroy(smokeB);
            if(Particle!=null) UnityEngine.Object.Destroy(Particle);
            if(Debris!=null) UnityEngine.Object.Destroy(Debris);
            if(noise!=null) UnityEngine.Object.Destroy(noise);
            if(simRuns!=null) foreach(var t in simRuns) if(t!=null) UnityEngine.Object.Destroy(t);
            VolumeEvolution.UseSim=false; FireSim.GroundLoaded=1; FireSim.AirLoaded=1; FireSim.NukeHave[0]=FireSim.NukeHave[1]=FireSim.NukeHave[2]=false;
            if(blueNoise!=null) UnityEngine.Object.Destroy(blueNoise);
        }
    }
}
