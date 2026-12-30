using System;
using System.Collections.Generic;
using UnityEngine;

namespace AnimatedMountainShrine;

// Camera-facing strokes are measured in model units, independent of resolution.
// Keep the animated geometry separate from the gameplay mesh and collider.
internal sealed partial class EffectGeometry
{
    internal const float Duration = Crown + 1.08f;
    // The bolts rise during the first half of the snap. The skull draws
    // during the second half, with the horns meeting at impact.
    private const float Launch = HandPose.SnapStart;
    private const float Crown = HandPose.Duration;
    private const float Meet = (Launch + Crown) * .5f;
    private const float Trace = Crown - Meet;
    // Keep the electrical burst short so the face is clear during the hold.
    private const float ArcDuration = .08f;
    private const float SkullHold = .24f;
    private const float SkullScale = .50f;
    private const float SkullMaxOpacity = .90f;
    private const float Pixel = SkullScale / 109f;
    internal readonly List<Vector3> Vertices = new(6800);
    internal readonly List<Color> Colors = new(6800);
    internal readonly List<int> Indices = new(31500);
    private readonly int[] handIndices, stoneIndices;
    private readonly Vector3[] stone;
    private Vector3 right, up, toward;
    private float opacityScale = 1f;
    private readonly Vector3[] path = new Vector3[40];
    private static readonly Color Crimson = new(1f, .013f, .052f);
    private static readonly Color Ivory = new(1f, .92f, .83f);

    // HybridOutline.svg, from the center of the muzzle to the crown. Mirror
    // the left half for the other current. Both travel at equal arc length.
    private static readonly (float x, float y)[] Half =
    {
        (240,274), (225,274), (213,272), (201,256), (194,216), (184,196),
        (163,175), (151,153), (150,118), (122,101), (107,119), (103,128),
        (103,155), (115,174), (125,204), (89,191), (61,161), (43,119),
        (70,92), (79,67), (115,39), (141,35), (176,72), (212,42), (240,35)
    };
    private static readonly (float x, float y)[] Eye =
        { (179,126), (199,138), (216,156), (221,174), (203,167), (186,148) };
    private static readonly float[] Length = ArcLength();

    private static float[] ArcLength()
    {
        var lengths = new float[Half.Length];
        for (int i = 1; i < Half.Length; i++)
        {
            float x = Half[i].x - Half[i - 1].x, y = Half[i].y - Half[i - 1].y;
            lengths[i] = lengths[i - 1] + MathF.Sqrt(x * x + y * y);
        }
        return lengths;
    }

    internal EffectGeometry(int[] handIndices, Vector3[] stone, int[] stoneIndices)
    {
        this.handIndices = handIndices;
        this.stone = stone;
        this.stoneIndices = stoneIndices;
    }

    private static float Ease(float a, float b, float t)
    {
        float x = Math.Clamp((t - a) / (b - a), 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static float Pulse(float t, float a, float b, float c, float d) =>
        Ease(a, b, t) * (1 - Ease(c, d, t));

    private const float FlashStart = Crown - .05f;
    private const float FlashEnd = Crown + .089f;
    // Dim only the layers that cover the stone, leaving the arcs at full power.
    private const float SurfaceStrength = .30f;

    // Deterministic jitter at a fixed tick. Never advance the game's RNG.
    private static float Noise(int n)
    {
        float f = MathF.Sin(n * 12.9898f) * 4375.23f;
        return f - MathF.Floor(f);
    }

    private void Vertex(Vector3 p, Color color, float opacity)
    {
        color.a = Math.Clamp(opacity, 0, 1) * opacityScale;
        Vertices.Add(p);
        Colors.Add(color);
    }

    private void Triangle(int a, int b, int c)
    {
        Indices.Add(a); Indices.Add(b); Indices.Add(c);
    }

    private readonly Vector3[] normals = new Vector3[954];

    // The current runs over the actual fingers, so their shadowed undersides
    // separate the cream and orange patches even in the brightest frame.
    private void Plasma(Vector3[] hand, float t, float power, float light)
    {
        Array.Clear(normals, 0, hand.Length);
        for (int i = 0; i < handIndices.Length; i += 3)
        {
            int a = handIndices[i], b = handIndices[i + 1], c = handIndices[i + 2];
            var n = Vector3.Cross(hand[b] - hand[a], hand[c] - hand[a]);
            normals[a] += n; normals[b] += n; normals[c] += n;
        }

        float age = t - Crown;
        float cooling = Ease(.015f, .063f, age);
        int first = Vertices.Count;
        for (int i = 0; i < hand.Length; ++i)
        {
            var p = hand[i];
            var n = normals[i].normalized;
            float h = Math.Clamp(p.z * .24f, 0, 1);
            float wave = MathF.Sin(6 * p.x + 4 * p.y + 5 * p.z - 61 * age)
                + .55f * MathF.Sin(8 * p.y - 7 * p.z + 36 * age);
            float heat = .82f * h - .26f + .61f * n.z - .26f * n.x + .19f * wave - .34f * cooling;
            float ember = Ease(.01f, .27f, heat);
            float hot = Ease(.30f, .43f, heat);
            float white = Ease(.44f, .65f, heat);
            float glow = light * (.04f + .32f * h * h);
            // Let the stone show through the palm while retaining the hot knuckle highlights.
            float plasma = power * (.48f + .12f * ember + .16f * hot);
            float alpha = plasma + glow * (1 - plasma);
            float mix = plasma / Math.Max(.0001f, alpha);
            var color = new Color(1 - .76f * mix * (1 - ember),
                .02f + mix * (.34f * hot + .59f * white),
                .066f + mix * (.21f * (1 - ember) + .10f * hot + .66f * white));
            Vertex(p, color, alpha * SurfaceStrength);
        }
        foreach (int i in handIndices) Indices.Add(first + i);
        if (power <= .05f) return;

        // Reach around the side of the fist with a short arc that rejoins
        // the knuckle. Both ends follow the mesh through the dip and tilt.
        int tick = (int)((t - FlashStart) * 34);
        for (int side = -1; side <= 1; side += 2)
        {
            var outward = right * side;
            int seed = 107 * side + tick * 17;
            float lift = .53f * Noise(seed + 8);
            var lower = RimPoint(hand, outward, 1.68f + lift);
            var upper = RimPoint(hand, outward, 3.12f + lift);
            var middle = RimPoint(hand, outward, 2.37f + lift);
            var bend = middle + outward * (.08f + .16f * Noise(seed)) + up * (.25f * Noise(seed + 2));
            Glow(middle, .58f, .59f * power);
            Bolt(lower, bend, seed, .036f, power);
            Bolt(bend, upper, seed + 22, .032f, power);
            if (Noise(seed + 13) > .55f)
                Bolt(bend, bend + up * .32f + outward * .16f, seed + 47, .017f, power * .86f);

            var curl = upper + up * (.19f + .30f * Noise(seed + 7)) + outward * (.15f + .20f * Noise(seed + 6));
            var end = RimPoint(hand, outward, 3.98f);
            Bolt(upper, curl, seed + 65, .021f, power);
            Bolt(curl, end, seed + 85, .016f, power * .89f);
        }
    }

    private static Vector3 RimPoint(Vector3[] hand, Vector3 outward, float height)
    {
        float best = float.NegativeInfinity;
        Vector3 result = default;
        foreach (var p in hand)
        {
            float dz = p.z - height;
            float score = Vector3.Dot(p, outward) - 2f * dz * dz;
            if (score <= best) continue;
            result = p;
            best = score;
        }
        return result;
    }

    private void Surface(Vector3[] source, int[] triangles, float flash, float light)
    {
        int first = Vertices.Count;
        foreach (var p in source)
        {
            float h = Math.Clamp(p.z * .24f, 0, 1);
            float glow = light * (.04f + .32f * h * h);
            // Only the lip catches the white flash. Keep the supports in shadow.
            float white = flash * .58f * Ease(Pedestal.Top - .065f, Pedestal.Top, p.z);
            glow += flash * (.10f + .27f * Ease(.94f, Pedestal.Top, p.z));
            float alpha = white + glow * (1 - white);
            float mix = white / Math.Max(.0001f, alpha);
            Vertex(p, new Color(1, .02f + .89f * mix, .066f + .82f * mix), alpha * SurfaceStrength);
        }
        foreach (int i in triangles) Indices.Add(first + i);
    }

    private Vector3 Perpendicular(Vector3 a, Vector3 b)
    {
        var d = b - a;
        float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up);
        float len = MathF.Sqrt(x * x + y * y);
        return len < .00001f ? up : (up * x - right * y) / len;
    }

    // Each cross-section has a soft outer glow, crimson rim and hot center.
    private void Stroke(int count, float width, float intensity, float core, bool crown = false)
    {
        if (count < 2 || intensity < .006f || width < .0001f) return;
        Vector3 before = Perpendicular(path[0], path[1]);
        for (int i = 0; i < count; ++i)
        {
            var after = i + 1 == count ? before : Perpendicular(path[i], path[i + 1]);
            // Complete the miter with the other half's tangent at the crown.
            if (crown && i + 1 == count)
                after = before - right * (2 * Vector3.Dot(before, right));
            var normal = (before + after) / Math.Max(.68f, 1 + Vector3.Dot(before, after));
            before = after;
            var d = normal * width;
            var pos = path[i];
            int b = Vertices.Count;
            var hot = new Color(1, .013f + .91f * core, .052f + .78f * core);
            Vertex(pos - d * 3.5f, Crimson, 0);
            Vertex(pos - d * 2.2f, Crimson, .055f * intensity);
            Vertex(pos - d * 1.08f, Crimson, .34f * intensity);
            Vertex(pos - d, Crimson, intensity);
            Vertex(pos - d * .56f, Crimson, intensity);
            Vertex(pos - d * .44f, hot, intensity);
            Vertex(pos + d * .44f, hot, intensity);
            Vertex(pos + d * .56f, Crimson, intensity);
            Vertex(pos + d, Crimson, intensity);
            Vertex(pos + d * 1.08f, Crimson, .34f * intensity);
            Vertex(pos + d * 2.2f, Crimson, .055f * intensity);
            Vertex(pos + d * 3.5f, Crimson, 0);
            if (i == 0) continue;
            for (int j = b; j < b + 11; j++)
            {
                Triangle(j - 12, j - 11, j);
                Triangle(j, j - 11, j + 1);
            }
        }
    }

    private void Glow(Vector3 p, float radius, float strength)
    {
        if (strength < .001f) return;
        int first = Vertices.Count;
        Vertex(p, new Color(1, .13f, .17f), strength);
        for (int j = 0; j < 20; j++)
        {
            float angle = j * (MathF.PI / 10);
            var d = (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * radius;
            Vertex(p + d * .36f, Crimson, strength * .36f);
            Vertex(p + d, Crimson, 0);
        }
        for (int j = 0; j < 20; j++)
        {
            int a = first + 1 + j * 2, b = first + 1 + ((j + 1) % 20) * 2;
            Triangle(first, a, b); Triangle(a, b, a + 1); Triangle(a + 1, b, b + 1);
        }
    }

    private void Spark(Vector3 p, Vector3 axis, Vector3 cross, float strength)
    {
        if (strength < .01f) return;
        int i = Vertices.Count;
        Vertex(p, Ivory, strength);
        Vertex(p + axis, Crimson, 0); Vertex(p + cross, Crimson, strength);
        Vertex(p - axis, Crimson, 0); Vertex(p - cross, Crimson, strength);
        Triangle(i, i + 1, i + 2); Triangle(i, i + 2, i + 3);
        Triangle(i, i + 3, i + 4); Triangle(i, i + 4, i + 1);
    }

    private void Bolt(Vector3 a, Vector3 b, int seed, float width, float power, float progress = 1)
    {
        if (power <= .01f || progress <= 0) return;
        Vector3 axis = b - a, normal = Perpendicular(a, b);
        float distance = axis.magnitude;
        int steps = Math.Clamp((int)(distance * 8), 4, 14);
        float jitter = Math.Min(.16f, distance * .21f);
        path[0] = a;
        int count = 1;
        for (int j = 1; j <= steps; j++)
        {
            float u = (float)j / steps;
            var p = a + axis * u;
            if (j != steps)
                p += normal * ((2 * Noise(seed + j) - 1) * jitter) + axis * ((Noise(seed + 43 + j) - .5f) / steps);
            if (u >= progress)
            {
                path[count] = path[count - 1] + (p - path[count - 1]) * (1 + (progress - u) * steps);
                count++;
                break;
            }
            path[count++] = p;
        }
        Stroke(count, width * power, power, 1);
        if (progress < 1) Spark(path[count - 1], right * .13f, up * .026f, power);
    }

    private Vector3 center;
    private float scale;
    private Vector3 Project((float x, float y) p, int side) =>
        center + right * ((p.x - 240) * side * scale) + up * ((155 - p.y) * scale);

    private void TraceHalf(int side, float age, float width, float strength, float core)
    {
        float end = Math.Min(1, age / Trace) * Length[Length.Length - 1];
        int count = 0;
        path[count++] = Project(Half[0], side);
        for (int i = 1; i < Half.Length; i++)
        {
            Vector3 a = Project(Half[i - 1], side), b = Project(Half[i], side);
            float along = Math.Min(1, (end - Length[i - 1]) / (Length[i] - Length[i - 1]));
            path[count++] = a + (b - a) * along;
            if (along < 1) break;
        }
        Stroke(count, width, strength, core, age >= Trace && count == Half.Length);
        if (age < Trace)
        {
            var head = path[count - 1];
            Glow(head, .28f * SkullScale, strength * .57f);
            Spark(head, right * .185f, up * .034f, strength);
            Spark(head, up * .137f, right * .023f, strength);
            int tick = (int)(age * 53) + side * 193;
            Bolt(head, head + right * (-side * .21f) + up * (.23f * Noise(tick)), tick, .021f, strength);
        }
    }

    // A pair of finer strokes forks upward from the jaw as the eyes brighten.
    private void DrawJawLine(int side, float age, float width, float intensity, float core)
    {
        float progress = Ease(Trace * .25f, Trace * .70f, age);
        float strength = intensity * (1 - Ease(Trace + SkullHold - .055f, Trace + SkullHold, age));
        if (progress <= 0 || strength < .006f) return;

        var root = Project(Half[1], side) + up * (width * .34f);
        var bend = Project((222, 233), side);
        var tip = Project((224, 221), side);
        path[0] = root;
        path[1] = root + (bend - root) * Math.Min(1, progress / .77f);
        if (progress > .77f)
            path[2] = bend + (tip - bend) * ((progress - .77f) / .23f);
        Stroke(progress > .77f ? 3 : 2, width * .46f, strength, core);
    }

    private void DrawEye(int side, float age)
    {
        float show = (.48f + .52f * Ease(0, .035f, age))
            * (1 - Ease(Trace + SkullHold - .038f, Trace + SkullHold, age));
        if (show <= 0) return;
        var midpoint = Project((201, 151), side);
        Glow(midpoint, .46f * SkullScale, show * .48f);
        // Closed red contour and filled ivory eye.
        for (int i = 0; i < Eye.Length; i++) path[i] = Project(Eye[i], side);
        path[Eye.Length] = path[0];
        Stroke(Eye.Length + 1, .043f * SkullScale * show, show, 0);
        int first = Vertices.Count;
        for (int i = 0; i < Eye.Length; i++)
        {
            Vertex(path[i], Ivory, show);
            if (i >= 2) Triangle(first, first + i - 1, first + i);
        }
        Spark(midpoint, right * (.32f * SkullScale), up * (.025f * SkullScale), Pulse(age, Trace - .02f, Trace, Trace + .025f, Trace + ArcDuration));
    }

    // Brief broken currents, separated by dark frames. Keep each afterimage
    // still for its short lifetime so the remaining horn shapes read clearly.
    private void Remnant(int side, int first, int last, bool final)
    {
        int seed = side * 51 + (final ? 153 : 314);
        int count = 0;
        var offset = right * (side * (final ? -.065f : -.025f)) + up * (final ? .061f : .022f);
        for (int i = first; i <= last; ++i)
        {
            var p = Project(Half[i], side) + offset;
            if (i > first)
            {
                var a = path[count - 1];
                path[count++] = (p + a) * .5f + Perpendicular(a, p) * (.083f * (Noise(seed + i) - .5f));
            }
            path[count++] = p;
        }
        Stroke(count, final ? .011f : .015f, final ? .68f : .92f, 0);
    }

    private void Afterimage(float elapsed)
    {
        bool final = elapsed >= .116f;
        if (!final && (elapsed < .036f || elapsed >= .08f)) return;
        for (int side = -1; side <= 1; side += 2)
        {
            Remnant(side, final ? 4 : 2, final ? 7 : 9, final);
            Remnant(side, final ? 12 : 10, final ? 15 : 17, final);
            Remnant(side, final ? 18 : 17, final ? 20 : 22, final);
            if (!final) Bolt(Project(Eye[0], side), Project(Eye[3], side), 84 * side, .014f, .76f);
        }
    }

    private void Skull(float age)
    {
        center = new Vector3(.53f, 0, 5.20f + .085f * Ease(0, Trace, age));
        float peak = (age - Trace) / .044f;
        float swell = MathF.Exp(-peak * peak);
        scale = (.909f + .045f * swell) * Pixel;
        float sinceClosure = age - Trace;
        if (age < 0 || sinceClosure >= SkullHold + .156f) return;

        opacityScale = SkullMaxOpacity;
        if (sinceClosure >= SkullHold)
        {
            Afterimage(sinceClosure - SkullHold);
            opacityScale = 1f;
            return;
        }

        // Keep the eyes and white core bright until just before the breakup.
        float intensity = .52f + .48f * Ease(0, .012f, age);
        float thin = Ease(SkullHold - .054f, SkullHold - .037f, sinceClosure);
        float width = (6.5f + 5.7f * swell) * Pixel * (1 - .36f * thin);
        float core = Ease(0, .009f, age) * (1 - .41f * thin);
        int tick = (int)(age * 35);
        for (int side = -1; side <= 1; side += 2)
        {
            TraceHalf(side, age, width, intensity, core);
            DrawJawLine(side, age, width, intensity, core);
            DrawEye(side, age);

            if (sinceClosure >= ArcDuration) continue;
            // Fork from the horns across the cheeks and back to the jaw.
            float power = Ease(Trace * .48f, Trace, age) * (1 - Ease(.026f, ArcDuration, sinceClosure));
            int seed = 319 * side + 29 * tick;
            var fork = Project(Half[8], side) + right * (side * .14f * Noise(seed));
            Bolt(Project(Half[19 + (tick & 1)], side), fork, seed, .018f, power);
            Bolt(fork, Project(Half[3], side), seed + 32, .023f, power);
            Bolt(fork, Project(Half[15], side), seed + 61, .014f, .86f * power);
        }
        opacityScale = 1f;
    }

    internal void Build(float t, Vector3[] hand, Vector3 viewRight, Vector3 viewUp)
    {
        right = viewRight;
        up = viewUp;
        toward = Vector3.Cross(up, right);
        Vertices.Clear(); Colors.Clear(); Indices.Clear();

        // Matched coincident vertices in the standard and coated meshes.
        Vector3 Point(int bare, int coated) => hand[hand.Length == 901 ? bare : coated];
        var tip = Point(136, 19);
        var left = Point(401, 374);
        var thumb = Point(868, 574);
        var back = Point(224, 303);
        int tick = (int)(t * 23);
        float charge = .56f * Pulse(t, .02f, .09f, .10f, .164f) + .74f * Pulse(t, .195f, .25f, .285f, .335f)
                    + .86f * Pulse(t, HandPose.ThirdPull, .443f, .465f, .51f)
                    + Pulse(t, Launch - .145f, Launch - .046f, Launch + .006f, Crown - .01f);
        float sinceImpact = t - Crown;
        float flash = Pulse(t, FlashStart, Crown - .002f, Crown + .039f, FlashEnd);
        // Keep the white flash short. As it cools, hold a softer red light
        // on the stone and above the fist until the skull breaks apart.
        float afterglow = Pulse(sinceImpact, .039f, .089f, SkullHold - .075f, SkullHold);
        float light = .28f * Pulse(sinceImpact, -.067f, 0, .039f, .089f) + .82f * afterglow;
        if (light + flash > 0)
        {
            if (flash > 0) Plasma(hand, t, flash, light);
            else Surface(hand, handIndices, 0, light);
            Surface(stone, stoneIndices, flash, light);
        }
        if (charge > 0)
        {
            var high = Point(299, 190);
            var low = Point(453, 450);
            Bolt(high, Point(871, 579), 661 + tick, .018f, charge);
            Bolt(low, high, 717 + tick, .018f, charge);
            if (t > .17f) Bolt(tip, low, 773 + tick, .018f, charge);
            if (t > .19f) Bolt(low, Point(633, 243), 431 + tick, .016f, charge * .83f);
            if (t > .34f) Bolt(Point(467, 440), Point(126, 29), 829 + tick, .018f, charge);
            Spark(tip, right * .19f, up * .023f, charge);
        }

        float crackle = Pulse(sinceImpact, -.043f, .001f, .02f, .202f);
        if (crackle > 0)
        {
            Bolt(back, Point(387, 386), 325 + tick, .026f, crackle);
            Bolt(back, Point(797, 905), 334 + tick, .026f, crackle);
            Bolt(Point(467, 440), Point(156, 49), 343 + tick, .026f, crackle);
            Bolt(left, Point(56, 110), 352 + tick, .026f, crackle);
            Bolt(thumb, Point(731, 625), 361 + tick, .026f, crackle);
        }
        if (t < Launch) return;
        BaseImpact(sinceImpact);
        var origin = (left + thumb) * .5f + toward * .08f;
        float blast = Pulse(sinceImpact, -.033f, -.005f, 0, .123f);
        Glow(origin + toward * .32f, 1.32f, blast * .78f + (1 - blast) * .30f * afterglow);
        Spark(origin, right * 1.0f, up * .052f, blast);
        Spark(origin, up * .36f, right * .034f, blast);

        // Keep the flash on the knuckles, but scatter sparks just above the
        // three claw tips where they converge against the palm.
        var contact = (tip + Point(299, 190) + Point(453, 450)) / 3f;
        var sparkOrigin = contact + new Vector3(0, 0, .055f) + toward * .12f;
        for (int i = 0; i < 44; i++)
        {
            float dt = sinceImpact + .027f - .075f * Noise(i + 57);
            float f = Pulse(dt, 0, .014f, .042f, .17f + .19f * Noise(i + 100));
            if (f <= 0) continue;
            float angle = 6.283185f * Noise(i);
            Vector3 axis = right * MathF.Cos(angle) + up * MathF.Sin(angle);
            float radius = (1 - MathF.Exp(-dt * 3.6f)) * (.5f + Noise(i + 48));
            Spark(sparkOrigin + axis * radius - up * (dt * dt), axis * .069f, Vector3.Cross(axis, toward) * .017f, f);
        }

        float age = t - Meet;
        Skull(age);
        if (t >= Crown + ArcDuration) return;
        var jaw = Project(Half[0], 1);
        float progress = Ease(Launch, Meet, t);
        for (int i = 0; i < 2; i++)
        {
            Vector3 start = i == 0 ? left : thumb;
            // Stagger the release of the two arcs after the crown closes.
            float f = Pulse(t, Launch, Launch + .025f, Crown + .012f, Crown + ArcDuration - i * .013f);
            int seed = 527 + i * 132 + (int)(Math.Max(0, age) * 36);
            Glow(start + toward * .07f, .4f, .58f * f);
            Bolt(start, jaw, seed, .034f + .019f * (1 - Ease(0, .145f, age)), f, progress);
            if (age >= 0)
            {
                Bolt(start, back, seed + 79, .016f, .82f * f);
                Bolt((start + back) * .5f, jaw, seed + 13, .014f, .59f * f);
            }
        }
    }
}
