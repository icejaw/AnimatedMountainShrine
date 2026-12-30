using System;
using UnityEngine;

namespace AnimatedMountainShrine;

// Cross-sections from the wrist over the lip and into the ground drift.
// Inset and drop tuck each shoulder into the stone. Skew shifts the crest.
internal static class SandSpill
{
    private const int Columns = 7;

    private readonly struct Section
    {
        internal readonly float Along, Width, Radius, Height, Inset, Drop, Skew;

        internal Section(float along, float width, float radius, float height, float inset, float drop, float skew)
        {
            Along = along;
            Width = width;
            Radius = radius;
            Height = height;
            Inset = inset;
            Drop = drop;
            Skew = skew;
        }
    }

    private static readonly Section[] Front =
    {
        new(-.29f, .37f,  .57f, 1.235f, 0,     .08f,  0),
        new(-.32f, .54f,  .81f, 1.510f, 0,     .32f,  .06f),
        new(-.39f, .55f, 1.04f, 1.423f, .035f, .22f, -.02f),
        new(-.42f, .53f, 1.21f, 1.348f, .075f, .16f,  .05f),
        new(-.45f, .49f, 1.34f, 1.287f, .080f, .14f,  .04f),
        new(-.46f, .46f, 1.41f, 1.244f, .107f, .092f,  .03f),
        new(-.47f, .44f, 1.46f, 1.192f, .144f, .064f,  .02f),
        new(-.48f, .44f, 1.49f, 1.124f, .225f, .050f,  .01f),
        new(-.50f, .48f, 1.51f, 1.045f, .340f, .040f, -.02f),
        new(-.51f, .48f, 1.59f,  .839f, .480f, .11f, -.07f),
        new(-.44f, .84f, 1.83f,  .570f, .660f, .36f,  .04f),
        new(-.56f, .90f, 2.12f,  .337f, .690f, .37f,  .07f),
        new(-.51f, .95f, 2.34f, -.650f, .630f, .15f,  .03f),
    };

    // Narrower run on the opposite side, bending back toward the middle.
    private static readonly Section[] Back =
    {
        new(-.54f, .31f,  .68f, 1.230f, 0,     .07f,  0),
        new(-.52f, .44f,  .92f, 1.470f, .035f, .28f, -.05f),
        new(-.46f, .45f, 1.13f, 1.353f, .075f, .17f,  .04f),
        new(-.40f, .35f, 1.31f, 1.266f, .045f, .11f, -.07f),
        new(-.35f, .24f, 1.44f, 1.204f, .130f, .09f, -.03f),
        new(-.32f, .31f, 1.47f, 1.035f, .320f, .04f,  .03f),
        new(-.30f, .38f, 1.51f,  .803f, .390f, .14f,  .07f),
        new(-.21f, .68f, 1.68f,  .551f, .550f, .33f, -.02f),
        new(-.17f, .77f, 1.98f,  .302f, .610f, .29f, -.08f),
        new(-.21f, .80f, 2.15f, -.640f, .620f, .19f,  .02f),
    };

    // Both spills share the ground renderer and stay fixed during the wrist dip.
    internal static void Append(Mesh mesh)
    {
        var points = mesh.vertices;
        var colors = mesh.colors32;
        var uv = mesh.uv;
        var indices = mesh.triangles;
        int next = points.Length, index = indices.Length;
        int rows = Front.Length + Back.Length;
        Array.Resize(ref points, next + rows * Columns);
        Array.Resize(ref colors, points.Length);
        Array.Resize(ref uv, points.Length);
        Array.Resize(ref indices, index + (rows - 2) * (Columns - 1) * 6);

        void Strip(int side, Section[] sections)
        {
            int start = next;
            foreach (var s in sections)
            {
                void Point(float across, float depth)
                {
                    float along = s.Along + across * s.Width;
                    points[next] = Pedestal.Point(side, along, s.Radius - s.Inset * depth, s.Height - s.Drop * depth);
                    // Green selects the sand or snow layer in the shrine’s splat shader.
                    colors[next] = new Color32(0, 255, 0, 255);
                    uv[next] = new Vector2(.52f - .067f * (s.Radius - s.Height + .8f), .53f + .067f * along);
                    next++;
                }
                Point(-1, 1);
                Point(-.69f, .52f + s.Skew);
                Point(-.32f, .16f + s.Skew);
                Point(0, 0);
                Point(.29f, .10f - s.Skew);
                Point(.74f, .65f - s.Skew);
                Point(1, 1);
            }
            for (int row = 0; row < sections.Length - 1; row++)
            for (int col = 0; col < Columns - 1; col++)
            {
                int a = start + row * Columns + col, b = a + Columns;
                indices[index++] = a;
                indices[index++] = b;
                indices[index++] = b + 1;
                indices[index++] = a;
                indices[index++] = b + 1;
                indices[index++] = a + 1;
            }
        }

        Strip(1, Front);
        Strip(3, Back);
        mesh.vertices = points;
        mesh.colors32 = colors;
        mesh.uv = uv;
        mesh.triangles = indices;
    }
}
