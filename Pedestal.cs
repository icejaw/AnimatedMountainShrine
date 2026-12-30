using System.Collections.Generic;
using UnityEngine;

namespace AnimatedMountainShrine;

// The shrine's model space has Z up. Ground is at about Z = 0.32.
internal sealed class Pedestal
{
    internal const float Ground = .32f;
    internal const float Top = 1.20f;
    private const float Seat = Top + .055f;
    internal const float HandLift = Seat - Ground;
    internal const float Center = .44f;
    internal const float SlabBottom = .965f;
    internal const float HalfSlab = 1.41f;
    private const float Rim = HalfSlab - .17f;
    private const float HalfSeat = Rim - .045f;
    private const float Foot = .18f;
    private const float Lintel = .82f;
    private const float Inset = .055f;
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector2> uv = new();
    private readonly List<int> triangles = new();

    // Atlas layout and texel densities match tools/bake_stone.py.
    private enum Surface { Wall, Slab, Top, Recess, Shadow, Cut }
    private int atlasSide;

    private Vector2 AtlasUV(Surface surface, Vector3 point, int corner)
    {
        float x = point.x - Center, y = point.y;
        float along = atlasSide switch { 0 => x, 1 => y, 2 => -x, _ => -y };
        Vector2 pixel;
        switch (surface)
        {
            case Surface.Top:
                pixel = new Vector2(256 + 168*x, 768 + 168*y);
                break;
            case Surface.Recess:
                pixel = new Vector2(714 + 144*along, 576 + 128*atlasSide + 144*(point.z-.5f));
                break;
            case Surface.Wall:
            case Surface.Slab:
                float row = surface == Surface.Slab
                    ? 184 + 168*(point.z-SlabBottom)
                    : System.Math.Max(4, 20 + 168*(point.z-Foot));
                pixel = new Vector2(256 + 512*(atlasSide%2) + 168*along, 256*(atlasSide/2) + row);
                break;
            default:
                // Separate swatches for the small fractures and undersides.
                float u = surface == Surface.Cut ? 982 : 932;
                pixel = new Vector2(u + (corner is 1 or 2 ? 24 : 0), 558 + 128*atlasSide + (corner >= 2 ? 24 : 0));
                break;
        }
        return pixel / 1024f;
    }

    internal Mesh CreateMesh()
    {
        Build();
        var mesh = new Mesh { name = "AnimatedMountainShrine Pedestal" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        // Red selects the stone layer on shrines with a sand or snow splat map.
        var colors = new Color32[vertices.Count];
        System.Array.Fill(colors, new Color32(255, 0, 0, 255));
        mesh.colors32 = colors;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        return mesh;
    }

    private void Build()
    {
        for (int side = 0; side < 4; side++)
        {
            atlasSide = side;
            Support(side);
            Slab(side);
        }

        // Extend the footing below ground to meet uneven terrain.
        const float bottom = -2.65f;
        var baseRing = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            atlasSide = i;
            var a = WallPoint(i, -1, 0, Foot);
            var b = WallPoint(i, 1, 0, Foot);
            baseRing[i] = new Vector3(a.x, a.y, bottom);
            Quad(Surface.Wall, baseRing[i], new Vector3(b.x, b.y, bottom), b, a);
        }
        Quad(Surface.Shadow, baseRing[3], baseRing[2], baseRing[1], baseRing[0]);
    }

    internal static Vector3 Point(int side, float along, float radius, float z) => side switch
    {
        0 => new(Center+along, -radius, z),
        1 => new(Center+radius, along, z),
        2 => new(Center-along, radius, z),
        _ => new(Center-radius, -along, z)
    };

    internal static Vector3 FitDriftPoint(Vector3 point)
    {
        // Broaden the drift without raising the pile through the slab.
        var p = new Vector3(.18f + 1.46f * point.x, 1.40f * point.y, .14f + .50f * point.z);
        // Curve only the buried skirt downward. The shallow original edge
        // could hang in the air on the downhill side of the wider footing.
        float below = System.Math.Max(0f, Ground - p.z);
        p.z -= 24f * below * below;
        return p;
    }

    internal static Vector3 FitCoverPoint(Vector3 point)
    {
        // Keep the palm intact. Ease the wide outer skirt into the square
        // seat and bury its open edge inside the stone even during the tilt.
        var p = point - new Vector3(Center, 0, Ground);
        const float inner = .80f;
        float radius = System.Math.Max(System.Math.Abs(p.x), System.Math.Abs(p.y));
        if (radius > inner)
        {
            float excess = radius - inner;
            float scale = (inner + excess / (1f + excess / (HalfSeat - inner))) / radius;
            p.x *= scale;
            p.y *= scale;
        }
        if (p.z < 0) p.z *= .22f;
        return p;
    }

    // Carry the footprint beneath the slab straight down to the footing.
    private static Vector3 WallPoint(int side, float u, float inset, float z)
    {
        const float halfWidth = 1.235f, halfDepth = 1.275f;
        return side % 2 == 0
            ? Point(side, u * halfWidth, halfDepth - inset, z)
            : Point(side, u * halfDepth, halfWidth - inset, z);
    }

    private void Support(int side)
    {
        Vector3 P(float u, float inset, float z) => WallPoint(side, u, inset, z);
        void Wall(float a, float i, float b, float j, Surface shade) =>
            Quad(shade, P(a,i,Foot), P(b,j,Foot), P(b,j,Lintel), P(a,i,Lintel));

        // One continuous recessed face between the two corner supports.
        const float left = -.755f, right = .755f;
        Wall(-1, 0, left, 0, Surface.Wall);
        Wall(left, 0, left, Inset, Surface.Shadow);
        Wall(left, Inset, right, Inset, Surface.Recess);
        Wall(right, Inset, right, 0, Surface.Shadow);
        Wall(right, 0, 1, 0, Surface.Wall);
        Quad(Surface.Shadow, P(left,0,Foot), P(right,0,Foot),
            P(right,Inset,Foot), P(left,Inset,Foot));
        Quad(Surface.Shadow, P(left,0,Lintel), P(left,Inset,Lintel),
            P(right,Inset,Lintel), P(right,0,Lintel));
        Quad(Surface.Wall, P(-1,0,Lintel), P(1,0,Lintel),
            P(1,0,SlabBottom), P(-1,0,SlabBottom));
        Quad(Surface.Shadow, P(-1,0,SlabBottom), P(1,0,SlabBottom),
            Point(side,HalfSlab,HalfSlab,SlabBottom), Point(side,-HalfSlab,HalfSlab,SlabBottom));
    }

    private void Slab(int side)
    {
        // Each edge is described by the intact rim and a few broken facets.
        // A chip lowers the side and cuts back into the horizontal surface.
        const float r = HalfSlab;
        var center = new Vector3(Center, 0, Seat);
        var rim = Point(side, -Rim, Rim, Top);
        var seat = Point(side, -HalfSeat, HalfSeat, Seat);
        var lower = Point(side, -r, r, SlabBottom);
        var edge = Point(side, -r, r, Top);
        var surface = edge;
        bool chipped = false;

        // The front right corner is shared by the first two sides.
        var cornerEdge = new Vector3(Center+r, -r, Top-.145f);
        var cornerTop = new Vector3(Center+r-.075f, -r+.09f, Top);
        if (side == 1)
        {
            edge = cornerEdge;
            surface = cornerTop;
            chipped = true;
        }

        void Span(float x, float cut = 0, float drop = 0)
        {
            var nextLower = Point(side, x, r, SlabBottom);
            var nextEdge = Point(side, x, r, Top-drop);
            var nextSurface = Point(side, x, r-cut, Top);
            bool broken = cut > 0;
            if (side == 0 && x == r)
            {
                nextEdge = cornerEdge;
                nextSurface = cornerTop;
                broken = true;
            }
            Quad(Surface.Slab, lower, nextLower, nextEdge, edge);
            if (broken) Triangle(Surface.Shadow, edge, nextEdge, nextSurface);
            if (chipped) Triangle(Surface.Cut, edge, nextSurface, surface);

            // Project each broken edge onto the straight inner rim so the
            // weathering stays outside the shallow bevel around the wrist.
            float u = x / (r - cut);
            var nextRim = Point(side, u * Rim, Rim, Top);
            var nextSeat = Point(side, u * HalfSeat, HalfSeat, Seat);
            Quad(Surface.Top, surface, nextSurface, nextRim, rim);
            Quad(Surface.Top, rim, nextRim, nextSeat, seat);
            Triangle(Surface.Top, center, seat, nextSeat);
            rim = nextRim;
            seat = nextSeat;
            lower = nextLower;
            edge = nextEdge;
            surface = nextSurface;
            chipped = broken;
        }

        switch (side)
        {
            case 0:
                Span(-.98f);
                Span(-.84f, .10f, .075f);
                Span(-.76f, .058f, .115f);
                Span(-.66f);
                Span(r-.26f);
                break;
            case 1:
                Span(-r+.21f);
                Span(.42f);
                Span(.52f, .085f, .08f);
                Span(.65f);
                break;
            case 2:
                Span(-.49f);
                Span(-.34f, .07f, .10f);
                Span(-.25f);
                break;
        }
        Span(r);
    }

    private void Triangle(Surface sample, Vector3 a, Vector3 b, Vector3 c)
    {
        int first = vertices.Count;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        uv.Add(AtlasUV(sample, a, 0));
        uv.Add(AtlasUV(sample, b, 1));
        uv.Add(AtlasUV(sample, c, 2));
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
    }

    private void Quad(Surface sample, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Triangle(sample, a, b, c);
        int first = vertices.Count - 3;
        vertices.Add(d);
        uv.Add(AtlasUV(sample, d, 3));
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }
}
