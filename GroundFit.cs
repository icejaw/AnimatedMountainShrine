using System;
using RoR2;
using UnityEngine;

namespace AnimatedMountainShrine;

// Only the stationary sand or snow child needs a terrain fit. Sample once
// after placement, including when ModelLocator has detached the model.
internal sealed class GroundFit : MonoBehaviour
{
    // The drift reaches 3.1 units from the model origin. Its local +Z is up.
    private const int Radius = 4;
    private const float Step = .85f;
    // A corner of the grid can be over 5 units downhill on a 50° slope.
    private const float Reach = 6f;
    private Mesh? fitted;

    private void Start()
    {
        try
        {
            var filter = GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh) return;
            var drops = SampleGround();
            var points = filter.sharedMesh.vertices;
            float adjustment = Lower(points, drops);
            if (adjustment <= 0) return;

            // Leave the cached flat mesh alone, even for another shrine nearby.
            fitted = Instantiate(filter.sharedMesh);
            fitted.name = "AnimatedMountainShrine Fitted Drift";
            fitted.vertices = points;
            fitted.RecalculateNormals();
            fitted.RecalculateTangents();
            fitted.RecalculateBounds();
            filter.sharedMesh = fitted;
            Debug.Log($"[AnimatedMountainShrine] Fitted drift at {transform.position}, maximum drop {adjustment:F2} model units.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AnimatedMountainShrine] Keeping the default drift. {ex}");
        }
    }

    private float[,] SampleGround()
    {
        var drops = new float[2 * Radius + 1, 2 * Radius + 1];
        var down = transform.TransformVector(new Vector3(0, 0, -1));
        float scale = down.magnitude;
        if (scale < .0001f) return drops;
        const float above = 1f;
        for (int i = -Radius; i <= Radius; i++)
        for (int j = -Radius; j <= Radius; j++)
        {
            var origin = transform.TransformPoint(new Vector3(i * Step, j * Step, Pedestal.Ground + above));
            if (!Physics.Raycast(origin, down, out var hit, (above + Reach) * scale,
                LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) continue;
            // Never lift the drift into the slab on the uphill side.
            float drop = hit.distance / scale - above;
            // Limit stretching if the probe reaches a lower floor across a ledge.
            if (drop > .025f) drops[i + Radius, j + Radius] = Math.Min(drop, 3.7f);
        }
        return drops;
    }

    private static float Lower(Vector3[] points, float[,] drops)
    {
        float maximum = 0;
        for (int k = 0; k < points.Length; k++)
        {
            var p = points[k];
            if (p.z >= Pedestal.SlabBottom) continue;
            float x = Mathf.Clamp(p.x / Step + Radius, 0, 2 * Radius);
            float y = Mathf.Clamp(p.y / Step + Radius, 0, 2 * Radius);
            int i = Math.Min((int)x, 2 * Radius - 1), j = Math.Min((int)y, 2 * Radius - 1);
            float a = Mathf.Lerp(drops[i, j], drops[i + 1, j], x - i);
            float b = Mathf.Lerp(drops[i, j + 1], drops[i + 1, j + 1], x - i);
            float drop = Mathf.Lerp(a, b, y - j);
            if (drop <= 0) continue;

            // Follow the slope fully at the buried rim and taper the adjustment
            // to zero at the underside of the slab so both spills stay attached.
            float weight = Mathf.Clamp01((Pedestal.SlabBottom - p.z) / (Pedestal.SlabBottom - .05f));
            points[k].z -= drop * weight;
            maximum = Math.Max(maximum, drop * weight);
        }
        return maximum;
    }

    private void OnDestroy()
    {
        if (fitted) Destroy(fitted);
    }
}
