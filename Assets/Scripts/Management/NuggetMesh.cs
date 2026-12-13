using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The gold nugget Mother Lode's carrier spills (MotherLode): a cluster of one big and two small lumpy rocks, built in code so
/// it needs no asset. Each lump is a once-divided icosphere with every point pushed in or out a little and the whole thing
/// flattened, drawn flat-shaded (every face has its own points) so the facets catch the light like cut gold. Build is pure:
/// the same seed always gives the same nugget
/// </summary>
public static class NuggetMesh
{
    /// <summary>The longest side of the built mesh's bounds, so the caller can scale it to any size on the road</summary>
    public const float LONGEST_SIDE = 1f;

    const int SUBDIVISIONS = 1;
    const float JITTER = 0.22f;     // how far a point strays from a round ball, as a share of its radius; rough enough to read as rock
    const float FLATTEN = 0.72f;    // squashes the height, so it sits like a lump on the road rather than a ball
    const int LUMPS = 3;

    /// <summary>Where each lump sits (as a share of the main lump's radius) and how big it is, in order</summary>
    static readonly Vector4[] LUMP_LAYOUT =
    {
        new Vector4(0f, 0f, 0f, 1f),
        new Vector4(0.85f, -0.2f, 0.25f, 0.55f),
        new Vector4(-0.6f, -0.15f, -0.55f, 0.45f),
    };

    /// <summary>A nugget, centred on the origin, its longest side LONGEST_SIDE across. Same seed, same nugget</summary>
    public static Mesh Build(int seed)
    {
        System.Random random = new System.Random(seed);
        List<Vector3> vertices = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<int> triangles = new List<int>();

        for (int lump = 0; lump < LUMPS; lump++)
        {
            Vector4 layout = LUMP_LAYOUT[lump];
            Vector3 centre = new Vector3(layout.x, layout.y, layout.z);
            Quaternion turn = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f);
            AddLump(random, vertices, normals, triangles, centre, layout.w, turn);
        }

        // Centred and scaled so the longest side is LONGEST_SIDE
        Bounds bounds = new Bounds(vertices[0], Vector3.zero);
        for (int i = 1; i < vertices.Count; i++)
            bounds.Encapsulate(vertices[i]);
        float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        float scale = LONGEST_SIDE / Mathf.Max(longest, 1e-4f);
        for (int i = 0; i < vertices.Count; i++)
            vertices[i] = (vertices[i] - bounds.center) * scale;

        Mesh mesh = new Mesh { name = "Gold Nugget" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // One lump: the icosphere's points jittered once each (so shared corners stay joined), then a split, flat-shaded copy
    static void AddLump(System.Random random, List<Vector3> vertices, List<Vector3> normals, List<int> triangles,
        Vector3 centre, float size, Quaternion turn)
    {
        List<Vector3> points = new List<Vector3>();
        List<int> faces = new List<int>();
        Icosphere(points, faces);

        for (int i = 0; i < points.Count; i++)
        {
            float strength = 1f + (float)(random.NextDouble() * 2.0 - 1.0) * JITTER;
            Vector3 p = points[i] * strength;
            p.y *= FLATTEN;
            points[i] = centre + turn * p * size;
        }

        for (int f = 0; f < faces.Count; f += 3)
        {
            Vector3 a = points[faces[f]], b = points[faces[f + 1]], c = points[faces[f + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            // Face the winding outwards from the lump's middle, whichever way the icosphere's list happens to run
            if (Vector3.Dot(normal, (a + b + c) / 3f - centre) < 0f)
            {
                Vector3 swap = b;
                b = c;
                c = swap;
                normal = -normal;
            }

            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }
    }

    // A unit icosphere, divided SUBDIVISIONS times: its shared points and its faces
    static void Icosphere(List<Vector3> points, List<int> faces)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        Vector3[] corners =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        foreach (Vector3 corner in corners)
            points.Add(corner.normalized);

        int[] start =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        faces.AddRange(start);

        for (int round = 0; round < SUBDIVISIONS; round++)
        {
            Dictionary<long, int> middles = new Dictionary<long, int>();
            List<int> next = new List<int>();
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Middle(points, middles, a, b), bc = Middle(points, middles, b, c), ca = Middle(points, middles, c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces.Clear();
            faces.AddRange(next);
        }
    }

    static int Middle(List<Vector3> points, Dictionary<long, int> middles, int a, int b)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (middles.TryGetValue(key, out int found))
            return found;
        points.Add(((points[a] + points[b]) * 0.5f).normalized);
        middles[key] = points.Count - 1;
        return points.Count - 1;
    }
}
