using UnityEngine;
using VolumetricExplosionFX.Core;

namespace VolumetricExplosionFX.Rendering
{
    // The shadow, the fireball and the editor previews must read exactly the same atlas.
    internal static class FireSimBindings
    {
        static readonly string[] Slots={
            "_FireSimGround","_FireSimGround2","_FireSimGround3","_FireSimGround4",
            "_FireSimAir","_FireSimAir2","_FireSimNuke","_FireSimNuke2","_FireSimNukeAir"
        };

        static Vector4 Dimensions(FireSim.Variant v)
        {
            return new Vector4(v.Nx,v.Ny,v.Nz,v.Frames);
        }

        internal static void Bind(Material material,Texture3D[] textures,int level,bool shadow=false)
        {
            for(int i=0;i<textures.Length;i++)
                if(textures[i]!=null) material.SetTexture(Slots[i],textures[i]);
            material.SetVector("_SimDims",Dimensions(FireSim.Ground));
            material.SetVector("_SimAirDims",Dimensions(FireSim.Air));
            material.SetVector("_SimNukeDims",Dimensions(FireSim.Nuke));
            material.SetVector("_SimGeom",new Vector4(FireSim.Ground.Half,FireSim.Ground.Height,FireSim.Air.Half,FireSim.Air.Height));
            material.SetVector("_SimNukeGeom",new Vector4(FireSim.Nuke.Half,FireSim.Nuke.Height,0,0));
            material.DisableKeyword("VEFX_ORIGINAL");
            material.DisableKeyword("VEFX_DENSE");
            if(level==1&&!shadow) material.EnableKeyword("VEFX_ORIGINAL");
            if(level==3)
            {
                material.EnableKeyword("VEFX_DENSE");
                material.SetVector("_SimGroundLast",new Vector4(FireSim.Ground.LastWhole,FireSim.Ground2.LastWhole,FireSim.Ground3.LastWhole,FireSim.Ground4.LastWhole));
                material.SetVector("_SimAirLast",new Vector4(FireSim.Air.LastWhole,FireSim.Air2.LastWhole,0,0));
                material.SetVector("_SimNukeLast",new Vector4(FireSim.Nuke.LastWhole,FireSim.Nuke2.LastWhole,FireSim.NukeAir.LastWhole,0));
            }
        }
    }
}
