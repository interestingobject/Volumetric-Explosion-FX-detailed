using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using VolumetricExplosionFX.Core;

// Levels 1 and 2 stack frames along Z. Level 3 packs eight frames across X per row.
// RGBA is density, temperature, soot and advected dye (constant alpha for level 1).
public static class FireSimTexture
{
    public static Texture3D Ensure(int level,FireSim.Variant run)
    {
        string tier=FireSim.LevelName(level);
        string bin=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","firesim",tier,"fire_"+run.Name+".bin"));
        if(!File.Exists(bin)) throw new Exception("Baked fire simulation missing: "+bin+" (run Tools/firesim.py --bake).");
        int width=run.Width(level),height=run.Ny,depth=run.Depth(level);
        if(new FileInfo(bin).Length!=(long)width*height*depth*4)
            throw new Exception("Baked fire simulation size mismatch: "+bin);
        string stamp;
        using(var sha=System.Security.Cryptography.SHA256.Create())
        using(var file=File.OpenRead(bin))
            stamp="FireSim-"+tier+"-"+run.Name+"-"+Convert.ToBase64String(sha.ComputeHash(file));
        string path=FireSim.AssetPath(level,run.Name);
        var existing=AssetDatabase.LoadAssetAtPath<Texture3D>(path);
        if(existing!=null&&NoiseTexture.Current(path,stamp)) return existing;
        if(!AssetDatabase.IsValidFolder("Assets/FireSim")) AssetDatabase.CreateFolder("Assets","FireSim");
        if(level!=1&&!AssetDatabase.IsValidFolder("Assets/FireSim/"+tier)) AssetDatabase.CreateFolder("Assets/FireSim",tier);
        if(existing!=null) AssetDatabase.DeleteAsset(path);
        var tex=new Texture3D(width,height,depth,TextureFormat.RGBA32,false);
        tex.name=stamp; tex.wrapMode=TextureWrapMode.Clamp; tex.filterMode=FilterMode.Bilinear;
        byte[] bytes=File.ReadAllBytes(bin);
        var pixels=new Color32[width*height*depth];
        for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(bytes[4*i],bytes[4*i+1],bytes[4*i+2],bytes[4*i+3]);
        tex.SetPixels32(pixels); tex.Apply(false,false);
        AssetDatabase.CreateAsset(tex,path); AssetDatabase.SaveAssets();
        NoiseTexture.Stamp(path,stamp);
        return AssetDatabase.LoadAssetAtPath<Texture3D>(path);
    }
}
