using System;
using UnityEngine;

namespace AnimatedMountainShrine;

internal sealed partial class EffectGeometry
{
    // All motion is in the pedestal's own frame. Each camera sees the same
    // burst, even if it first renders the shrine partway through the clench.
    private void BaseImpact(float age)
    {
        if (age < 0 || age >= .56f) return;
        const float edge = Pedestal.HalfSlab;
        const float floor = Pedestal.Ground + .082f;
        for (int side = 0; side < 4; side++)
        {
            int seed = 1801 + side * 137;
            float dt = age - .024f * Noise(seed);
            if (dt <= 0) continue;

            // One fine arc per corner, with a short afterglow at the foot.
            float power = .56f * Pulse(dt, 0, .022f, .069f, .163f);
            float trail = .43f * Pulse(dt, .056f, .085f, .112f, .209f);
            if (power + trail > 0)
            {
                int tick = seed + (int)(dt * 27) * 29;
                var lip = Pedestal.Point(side, edge - .12f, edge, Pedestal.Top - .03f);
                var strike = Pedestal.Point(side, edge + .08f, edge + .18f, floor);
                var end = Pedestal.Point(side, .63f + .26f * Noise(seed + 2), edge + .24f, floor);
                Bolt(lip, strike, tick, .026f, power, Ease(0, .054f, dt));
                GroundArc(strike, end, tick + 11, .024f, trail, Ease(.056f, .116f, dt));
                Glow(lip, .19f, .24f * power);
                Glow(strike, .15f, .23f * trail);
            }

            // One larger flake and two small chips per side. Alternate the
            // launch height so the chips are split evenly between slab and foot.
            for (int i = 0; i < 3; i++)
            {
                int key = seed + 11 * i;
                float t = dt - .053f * Noise(key + 1);
                if (t <= 0) continue;
                bool fromSlab = (side + i) % 2 == 0;
                float size = i == 0 ? .107f + .045f * Noise(key + 2) : .041f + .042f * Noise(key + 2);
                float launch = fromSlab ? Pedestal.Top : floor + size;
                float speed = 2.1f + 1.8f * Noise(key + 3);
                float z = launch + t * (speed - 12f * t);
                // Ease out as each chip lands, including the shorter hops at the foot.
                float alpha = Ease(0, .022f, t) * Ease(0, .14f, z - Pedestal.Ground - size);
                if (alpha <= 0) continue;
                float along = (i - 1) * .98f + .36f * (Noise(key + 4) - .5f);
                float radius = edge + t * (.66f + .75f * Noise(key + 5));
                along += t * (.84f * Noise(key + 6) - .42f);
                var p = Pedestal.Point(side, along, radius, z);
                Chip(p, size, key, t, alpha);

                // One spark peels away from the largest chip on each side.
                if (i == 0 && t < .20f)
                {
                    float rise = 3.4f + .9f * Noise(key + 7);
                    var spark = Pedestal.Point(side, along + .16f + 2.2f * t, radius + .06f + 1.5f * t,
                        launch + .08f + t * (rise - 9f * t));
                    var across = Perpendicular(p, spark);
                    var axis = Vector3.Cross(across, toward);
                    Spark(spark, axis * .085f, across * .022f, .82f * Pulse(t, 0, .02f, .08f, .20f));
                }
            }
        }
    }

    // Bend in the plane of the ground, with the occasional upward kink.
    // Camera-facing jitter here would put some segments below the terrain.
    private void GroundArc(Vector3 start, Vector3 end, int seed, float width, float power, float progress)
    {
        if (power <= .01f || progress <= 0) return;
        var axis = end - start;
        var across = new Vector3(-axis.y, axis.x, 0).normalized;
        int steps = Math.Clamp((int)(axis.magnitude * 7), 4, 10);
        path[0] = start;
        int count = 1;
        for (int i = 1; i <= steps; i++)
        {
            var p = start + axis * ((float)i / steps);
            if (i < steps)
            {
                p += across * (.20f * Noise(seed + i) - .10f);
                p.z += .085f * Noise(seed + 37 + i);
            }
            float amount = Math.Min(1, progress * steps - (i - 1));
            if (amount <= 0) break;
            path[count] = path[count - 1] + (p - path[count - 1]) * amount;
            count++;
        }
        Stroke(count, width * power, power, 1);
    }

    // Uneven, tumbling stone facets. Only submit the visible faces because the
    // shared transparent discharge material draws both sides without depth writes.
    private void Chip(Vector3 p, float size, int seed, float t, float alpha)
    {
        float spin = 6.28f * Noise(seed + 7) + t * (5f + 7f * Noise(seed + 8));
        float angle = 6.28f * Noise(seed + 9);
        var axis = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0);
        var tangent = new Vector3(-axis.y, axis.x, 0);
        var vertical = new Vector3(0, 0, 1);
        var x = axis * size;
        var y = (tangent * MathF.Cos(spin) + vertical * MathF.Sin(spin)) * (.7f * size);
        var z = (vertical * MathF.Cos(spin) - tangent * MathF.Sin(spin)) * (size * (1 + .55f * Noise(seed + 10)));
        float heat = 1 - Ease(.025f, .215f, t);
        for (int i = 0; i < 8; i++)
        {
            var a = (i & 1) == 0 ? x : x * -.76f;
            var b = (i & 2) == 0 ? y : y * -.87f;
            var c = (i & 4) == 0 ? z + x * .42f - y * .25f : z * -.60f - x * .24f;
            var normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, a) < 0) normal = -normal;
            if (Vector3.Dot(normal, toward) <= 0) continue;
            normal = normal.normalized;
            float shade = .038f + .22f * Math.Max(0, .82f * normal.z - .46f * normal.x - .32f * normal.y);
            float ember = heat * (.12f + .5f * Math.Max(0, -normal.z));
            var color = new Color(shade + ember, shade * 1.07f + .08f * ember, shade * 1.24f + .09f * ember);
            int first = Vertices.Count;
            Vertex(p + a, color, alpha);
            Vertex(p + b, color, alpha);
            Vertex(p + c, color, alpha);
            Triangle(first, first + 1, first + 2);
        }
    }
}
