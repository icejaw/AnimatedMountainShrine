using System;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AnimatedMountainShrine;

// All vertices share the hand's local space. A single, temporary transparent
// mesh draws the flash, arcs, sparks and glyph. No networked objects or lights.
internal sealed class CrimsonEffect : IDisposable
{
    private readonly Renderer hand;
    private readonly Vector3[] displayed;
    private readonly EffectGeometry geometry;
    private GameObject? root;
    private Mesh? mesh;
    private Material? material;
    private float time;
    private bool disposed;

    internal CrimsonEffect(Renderer hand, Renderer stone, Vector3[] displayed, int[] triangles)
    {
        this.hand = hand;
        this.displayed = displayed;
        var baseMesh = stone.GetComponent<MeshFilter>().sharedMesh;
        geometry = new EffectGeometry(triangles, baseMesh.vertices, baseMesh.triangles);
        try
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Colored effect shader unavailable.");
            material = new Material(shader) { name = "AnimatedMountainShrine Crimson", renderQueue = 3001 };
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            // Let the flash sit exactly on the stone without fighting its depth.
            material.SetFloat("_ZBias", -1f);
            mesh = new Mesh { name = "AnimatedMountainShrine Discharge" };
            mesh.MarkDynamic();
            root = new GameObject("AnimatedMountainShrine Discharge") { layer = hand.gameObject.layer };
            root.transform.SetParent(hand.transform, false);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SceneCamera.onSceneCameraPreCull += Draw;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Advance(float seconds) => time = seconds;

    private void Draw(SceneCamera scene)
    {
        if (disposed || !mesh || !hand || !scene || !scene.camera) return;
        try
        {
            var model = hand.transform;
            var view = scene.camera.transform;
            geometry.Build(time, displayed, model.InverseTransformDirection(view.right),
                model.InverseTransformDirection(view.up));
            mesh!.Clear();
            if (geometry.Vertices.Count == 0) return;
            mesh.SetVertices(geometry.Vertices);
            mesh.SetColors(geometry.Colors);
            mesh.SetTriangles(geometry.Indices, 0, true);
        }
        catch (Exception ex)
        {
            Dispose();
            Debug.LogError($"[AnimatedMountainShrine] Could not draw the discharge. {ex}");
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        SceneCamera.onSceneCameraPreCull -= Draw;
        if (root) Object.Destroy(root);
        if (mesh) Object.Destroy(mesh);
        if (material) Object.Destroy(material);
    }
}
