using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AnimatedMountainShrine;

// Each joint carries one rigid cross-section. The palm stays fixed in joint space.
internal sealed class HandPose
{
    internal static bool Supports(string name, int count) =>
        (name == "ShrineBossMesh" && count == 901) ||
        (name == "ShrineBossMeshSandy" && count == 954);

    private readonly Digit[] digits;

    internal HandPose(Vector3[] rest, int[] triangles)
    {
        bool coated = rest.Length == 954;
        int middleEnd = coated ? 171 : 163;
        int tallEnd = coated ? 343 : 326;
        int shortEnd = coated ? 542 : 507;
        int palmStart = coated ? 615 : 507;
        int palmEnd = coated ? 837 : 729;
        var depth = FindLoops(rest, triangles, palmStart, palmEnd);
        static IEnumerable<int> Range(int start, int end) => Enumerable.Range(start, end - start);
        var thumb = Range(shortEnd, palmStart).Concat(Range(palmEnd, rest.Length));
        digits = new[]
        {
            new Digit(rest, depth, Range(0, middleEnd), Middle, .075f, .67f, -.047f, 77.782f, 8),
            new Digit(rest, depth, Range(middleEnd, tallEnd), Tall, .098f, .67f, 0, 72.874f, 8),
            new Digit(rest, depth, Range(tallEnd, shortEnd), Short, .052f, .67f, 0, 79.265f, 2, 11),
            // The coated thumb is split across two ranges surrounding the palm.
            new Digit(rest, depth, thumb, null, .28f, .72f, 0, -56f, 8)
        };
    }

    internal const float ThirdPull = .385f;
    private const float ThirdRelease = .51f;
    internal const float SnapStart = ThirdRelease + .10f;
    internal const float Duration = SnapStart + .08f;

    // Pitch toward the thumb (+X) around the wrist while the hand sinks.
    // Write to a separate array so the held pose never feeds back into the joints.
    internal static void Display(Vector3[] frame, Vector3[] displayed, float seconds, Transform? cover = null)
    {
        const float start = Duration - .06f;
        float t = Math.Clamp((seconds - start) / (Duration - start), 0f, 1f);
        float amount = t * t * (3f - 2f * t);
        float lift = Pedestal.HandLift - .115f * amount;
        float degrees = 4f * amount;
        // The sand/snow cap has its origin at the wrist, in Z-up model space.
        if (cover)
        {
            cover!.localPosition = new Vector3(Pedestal.Center, 0, Pedestal.Ground + lift);
            cover.localRotation = Quaternion.AngleAxis(degrees, Vector3.up);
        }
        float angle = degrees * (MathF.PI / 180f);
        float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
        for (int i = 0; i < frame.Length; i++)
        {
            var p = frame[i];
            if (amount > 0)
            {
                float x = p.x - Pedestal.Center, z = p.z - Pedestal.Ground;
                p.x = Pedestal.Center + cos * x + sin * z;
                p.z = Pedestal.Ground + cos * z - sin * x;
            }
            p.z += lift;
            displayed[i] = p;
        }
    }

    // Three attempts before the snap. The last is quicker, and each
    // release keeps a little more of the curl and thumb pivot.
    private static readonly (float time, float grip, float pivot)[] Beats =
    {
        (0f,            0f,    0f),
        (.08f,          .166f, .62f),
        (.10f,          .166f, .62f),
        (.155f,         .133f, .28f),
        (.19f,          .133f, .28f),
        (.27f,          .195f, .92f),
        (.29f,          .195f, .92f),
        (.36f,          .155f, .50f),
        (ThirdPull,     .155f, .50f),
        (.45f,          .213f, 1.0f),
        (.465f,         .213f, 1.0f),
        (ThirdRelease,  .17f,  .60f),
        (SnapStart,     .17f,  .60f),
        (Duration,      1f,    0f)
    };

    internal void Apply(Vector3[] frame, float time)
    {
        var (grip, pivot) = GripAt(time * Duration);
        foreach (var digit in digits) digit.Apply(frame, grip, pivot);
    }

    private static (float grip, float pivot) GripAt(float time)
    {
        if (time <= 0f) return (0f, 0f);
        if (time >= Duration) return (1f, 0f);
        int i = 1;
        while (time > Beats[i].time) i++;
        var a = Beats[i - 1];
        var b = Beats[i];
        float t = (time - a.time) / (b.time - a.time);
        t = t * t * (3f - 2f * t);
        float grip = a.grip + (b.grip - a.grip) * t;
        // Keep the base turned in until the full curl takes over. Moving it
        // back too early would add an outward flick at the start of the snap.
        float pivot = a.pivot + (b.pivot - a.pivot) * t;
        if (time > SnapStart)
        {
            float remaining = Math.Clamp((.55f - grip) / .25f, 0f, 1f);
            pivot = a.pivot * remaining * remaining * (3f - 2f * remaining);
        }
        return (grip, pivot);
    }

    // Count edge loops from the palm. Keying by position keeps vertices on
    // either side of a UV seam in the same joint on both supported meshes.
    private static Dictionary<Vector3, int> FindLoops(Vector3[] v, int[] triangles, int start, int end)
    {
        var edges = new Dictionary<Vector3, List<Vector3>>();
        foreach (var p in v) edges.TryAdd(p, new List<Vector3>(6));
        for (int i = 0; i < triangles.Length; i += 3)
        {
            for (int j = 0; j < 3; j++)
            {
                var a = v[triangles[i + j]];
                var b = v[triangles[i + (j + 1) % 3]];
                edges[a].Add(b);
                edges[b].Add(a);
            }
        }
        var depth = new Dictionary<Vector3, int>();
        var todo = new Queue<Vector3>();
        for (int i = start; i < end; i++)
            if (depth.TryAdd(v[i], 0)) todo.Enqueue(v[i]);
        while (todo.Count > 0)
        {
            var p = todo.Dequeue();
            foreach (var next in edges[p])
                if (depth.TryAdd(next, depth[p] + 1)) todo.Enqueue(next);
        }
        return depth;
    }

    private sealed class Digit
    {
        private readonly Section[] sections;
        private readonly Link[] links;
        private readonly Vector3[] directions;
        private readonly float delay, duration, lift, clawCurl;
        private readonly bool isThumb;

        public Digit(Vector3[] rest, Dictionary<Vector3, int> depths, IEnumerable<int> indices,
            Vector3[]? guide, float delay, float duration, float lift, float clawDegrees, params int[] bands)
        {
            isThumb = guide == null;
            this.delay = delay;
            this.lift = lift;
            this.duration = duration;
            clawCurl = clawDegrees * (MathF.PI / 180f);
            // The last two links form one rigid hook, pivoting at its widest loop.
            int linkCount = guide?.Length ?? 14;
            int tip = linkCount + 2;
            sections = new Section[tip + 1];
            for (int i = 0; i < sections.Length; i++) sections[i] = new Section();
            foreach (int i in indices)
            {
                int depth = depths[rest[i]];
                int index = depth;
                // Merge the four loops of each band into a single rigid joint.
                foreach (int band in bands) index -= Math.Clamp(depth - band, 0, 3);
                sections[index].Indices.Add(i);
            }

            var expected = Enumerable.Repeat(8, sections.Length).ToArray();
            expected[tip] = 1;
            for (int i = 0; i < bands.Length; i++) expected[bands[i] - 3 * i] = 32;
            var unique = new HashSet<Vector3>();
            for (int i = 0; i < sections.Length; i++)
            {
                var section = sections[i];
                unique.Clear();
                // Sum in double precision so reordering the vertices for a
                // different skin does not perturb the center of a section.
                double x = 0, y = 0, z = 0;
                foreach (int index in section.Indices)
                {
                    var p = rest[index];
                    if (!unique.Add(p)) continue;
                    x += p.x;
                    y += p.y;
                    z += p.z;
                }
                if (unique.Count != expected[i])
                    throw new InvalidOperationException("Unexpected shrine cross-section.");
                section.Center = new Vector3((float)(x / unique.Count),
                    (float)(y / unique.Count), (float)(z / unique.Count));
            }
            var claw = sections[linkCount];
            claw.Indices.AddRange(sections[tip - 1].Indices);
            claw.Indices.AddRange(sections[tip].Indices);
            for (int i = 1; i <= linkCount; i++)
            {
                var section = sections[i];
                section.Offsets = section.Indices.ConvertAll(index => rest[index] - section.Center).ToArray();
            }
            links = new Link[linkCount];
            directions = new Vector3[links.Length];
            for (int i = 0; i < links.Length; i++)
            {
                var delta = sections[i + 1].Center - sections[i].Center;
                links[i] = guide == null
                    ? new Link(delta, i, links.Length, clawCurl)
                    : new Link(delta, guide[i] - (i == 0 ? sections[0].Center : guide[i - 1]));
            }
            for (int i = 1; i < linkCount; i++)
                sections[i].Axis = (links[i - 1].Axis + links[i].Axis).normalized;
            // A reference axis in the curl plane avoids twisting the claw sideways.
            claw.Axis = new Vector3(0, 0, 1);
        }

        public void Apply(Vector3[] frame, float time, float pivot)
        {
            float t = Math.Clamp((time - delay) / duration, 0, 1);
            if (t == 0 && (!isThumb || pivot == 0)) return;
            t = t * t * (3 - 2 * t);
            // Briefly clear the thumb at mid-curl, then settle back onto the guide.
            float arc = MathF.Sin(MathF.PI * t);
            float clearance = lift * arc * arc * arc * arc;
            for (int i = 0; i < links.Length; i++)
                directions[i] = links[i].Direction(t, clearance);

            float angle = clawCurl * t + clearance;
            var center = sections[0].Center;
            float maxTurn = isThumb ? 11.8f * (MathF.PI / 180f) * t : 0;
            float turn = 0;
            for (int i = 0; i < links.Length; i++)
            {
                // Turn the thumb gradually across the three links around its band.
                // Rotate the link and its cross-section together, keeping the
                // original length and carrying the rigid claw onto the near side.
                var direction = turn == 0 ? directions[i] : new Turn(turn).Rotate(directions[i]);
                center += links[i].Length * direction;
                var axis = i + 1 == links.Length
                    ? new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle))
                    : (directions[i] + directions[i + 1]).normalized;
                float nextTurn = maxTurn * Math.Clamp((i - 5.5f) / 3f, 0, 1);
                sections[i + 1].Move(frame, center, axis, (turn + nextTurn) * .5f);
                turn = nextTurn;
            }
            if (isThumb && pivot > 0) PivotThumb(frame, pivot);
        }

        private void PivotThumb(Vector3[] frame, float amount)
        {
            // Swing the entire thumb from the palm on a slightly diagonal
            // axis so its claw passes beside the middle finger. Pin the root.
            var origin = sections[0].Center;
            var axis = new Vector3(.6f, -.8f, 0f);
            float angle = amount * 3.25f * (MathF.PI / 180f);
            float sin = MathF.Sin(angle), scale = 1f - MathF.Cos(angle);
            for (int i = 1; i <= links.Length; i++)
            {
                foreach (int index in sections[i].Indices)
                {
                    var tangent = Vector3.Cross(axis, frame[index] - origin);
                    frame[index] += tangent * sin + Vector3.Cross(axis, tangent) * scale;
                }
            }
        }
    }

    // Rotation about the shrine's local vertical axis.
    private readonly struct Turn
    {
        private readonly float sin, cos;

        public Turn(float angle)
        {
            sin = MathF.Sin(angle);
            cos = MathF.Cos(angle);
        }

        public Vector3 Rotate(Vector3 v) =>
            new(cos * v.x - sin * v.y, sin * v.x + cos * v.y, v.z);
    }

    private sealed class Section
    {
        public readonly List<int> Indices = new();
        public Vector3 Center, Axis;
        public Vector3[] Offsets = Array.Empty<Vector3>();

        public void Move(Vector3[] frame, Vector3 center, Vector3 axis, float yaw)
        {
            var rotation = yaw == 0 ? default : new Turn(yaw);
            // Shortest rotation between the rest and posed tangents.
            var k = Vector3.Cross(Axis, axis);
            float scale = 1 / (1 + Vector3.Dot(Axis, axis));
            for (int i = 0; i < Indices.Count; i++)
            {
                var v = Offsets[i];
                var turn = Vector3.Cross(k, v);
                var correction = Vector3.Cross(k, turn) * scale;
                frame[Indices[i]] = yaw == 0
                    ? center + v + turn + correction
                    : center + rotation.Rotate(v + turn + correction);
            }
        }
    }

    private readonly struct Link
    {
        public readonly Vector3 Axis;
        public readonly float Length;
        private readonly float pitch, curl, lateral;

        public Link(Vector3 delta, Vector3 target)
        {
            Length = delta.magnitude;
            Axis = delta / Length;
            target = target.normalized;
            pitch = MathF.Atan2(Axis.x, Axis.z);
            curl = MathF.Atan2(target.x * Axis.z - target.z * Axis.x,
                               target.x * Axis.x + target.z * Axis.z);
            lateral = target.y - Axis.y;
        }

        // Keep the existing base arc clear of the tall finger and curl the
        // outer half farther as the claw moves around the middle finger.
        public Link(Vector3 delta, int index, int count, float clawCurl)
        {
            Length = delta.magnitude;
            Axis = delta / Length;
            pitch = MathF.Atan2(Axis.x, Axis.z);
            const float baseCurl = -13f * (MathF.PI / 180f);
            const float mainCurl = -36f * (MathF.PI / 180f);
            float alongThumb = (float)index / count;
            float outer = MathF.Max(0f, 2f * alongThumb - 1f);
            // Lower the arch around the thumb band. Taper the extra bend
            // to zero at both ends so the base and claw keep their angles.
            float bend = index > 5 && index < 12 ? MathF.Sin((index - 5) * (MathF.PI / 7f)) : 0;
            curl = baseCurl + (mainCurl - baseCurl) * alongThumb + (clawCurl - mainCurl) * outer
                - 16f * (MathF.PI / 180f) * bend * bend;
            lateral = 0;
        }

        public Vector3 Direction(float t, float clearance)
        {
            // Curl in the XZ plane and converge across Y independently. A unit
            // direction preserves the original spacing between section centers.
            float angle = pitch + t * curl + clearance;
            float y = Axis.y + lateral * t;
            float radius = MathF.Sqrt(MathF.Max(0, 1 - y * y));
            return new Vector3(MathF.Sin(angle) * radius, y, MathF.Cos(angle) * radius);
        }
    }

    // Closed-pose guides, from the first mobile section to the claw base. Only
    // directions are used. The fingers uncurl slightly to reach lower on the palm.
    // The tall finger bows around the thumb. Actual lengths and widths come from the live mesh.
    private static readonly Vector3[] Middle =
    {
        new(-0.15f, 0f, 1.5f), new(-0.245f, 0f, 1.86f), new(-0.235f, 0f, 2.24f),
        new(-0.09f, 0f, 2.57f), new(0.15f, 0f, 2.79f), new(0.4436f, 0f, 2.9271f),
        new(0.7985f, 0f, 2.9581f), new(1.13344f, 0f, 2.84301f), new(1.35051f, 0f, 2.61937f),
        new(1.41781f, 0f, 2.38443f), new(1.37174f, 0f, 2.11701f), new(1.21659f, 0f, 1.83098f),
        new(1.01385f, 0f, 1.5679f),
    };

    private static readonly Vector3[] Tall =
    {
        new(-0.055f, 0.835f, 1.5f), new(-0.14f, 0.822f, 1.85f), new(-0.125f, 0.78f, 2.22f),
        new(-0.00584f, 0.71838f, 2.55083f), new(0.20287f, 0.66043f, 2.79059f), new(0.4939f, 0.61192f, 2.96542f),
        new(0.87938f, 0.54702f, 3.00963f), new(1.21943f, 0.46774f, 2.83805f), new(1.35724f, 0.36004f, 2.55829f),
        new(1.3396f, 0.28554f, 2.32814f), new(1.22797f, 0.25574f, 2.06482f), new(1.07317f, 0.21343f, 1.80215f),
        new(0.9174f, 0.18743f, 1.55791f),
    };

    private static readonly Vector3[] Short =
    {
        new(-0.115f, -0.798f, 1.5f), new(-0.145f, -0.793f, 2.023f), new(0.067f, -0.688f, 2.48f),
        new(0.28f, -0.607f, 2.7f), new(0.5424f, -0.5316f, 2.8205f), new(0.8309f, -0.4807f, 2.8147f),
        new(1.06244f, -0.38642f, 2.69103f), new(1.21035f, -0.34122f, 2.49043f), new(1.25564f, -0.26422f, 2.28699f),
        new(1.21374f, -0.24511f, 2.00324f), new(1.09043f, -0.23731f, 1.72564f), new(0.94094f, -0.19001f, 1.49135f),
    };
}
