using System;
using System.IO;
using UnityEngine;

namespace AnimatedMountainShrine;

internal static class StoneTexture
{
    private static Texture2D? albedo;
    private static Texture2D? normal;
    private static Texture2D? emptyLayer;

    // Preserve the original shader and its variant settings. Only the new
    // renderer gets the atlas, so the hand and other shrines are unaffected.
    internal static MaterialPropertyBlock Properties(Material material)
    {
        if (!albedo) albedo = Load("Stone.png", false);
        if (!normal) normal = Load("StoneNormal.png", true);
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", albedo);
        properties.SetTexture("_NormalTex", normal);
        // The standard hand projects blood over flat upward-facing surfaces.
        // Keep this override local to the slab. Sand and snow use other maps.
        if (material.HasProperty("_SnowTex") && material.GetTexture("_SnowTex") is Texture layer
            && layer && layer.name == "texBloodSplatterAlpha")
        {
            if (!emptyLayer)
            {
                emptyLayer = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                emptyLayer.SetPixel(0, 0, Color.clear);
                emptyLayer.Apply(false, true);
            }
            properties.SetFloat("_SnowBias", -10f);
            properties.SetTexture("_SnowTex", emptyLayer);
        }
        return properties;
    }

    private static Texture2D Load(string file, bool linear)
    {
        using var stream = typeof(StoneTexture).Assembly.GetManifestResourceStream("AnimatedMountainShrine." + file)
            ?? throw new InvalidOperationException($"Missing embedded texture {file}");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
        {
            name = "AnimatedMountainShrine " + file,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        if (ImageConversion.LoadImage(texture, bytes.ToArray(), true)) return texture;
        UnityEngine.Object.Destroy(texture);
        throw new InvalidDataException($"Cannot decode {file}");
    }

    internal static void Release()
    {
        if (albedo) UnityEngine.Object.Destroy(albedo);
        if (normal) UnityEngine.Object.Destroy(normal);
        if (emptyLayer) UnityEngine.Object.Destroy(emptyLayer);
        albedo = normal = emptyLayer = null;
    }
}
