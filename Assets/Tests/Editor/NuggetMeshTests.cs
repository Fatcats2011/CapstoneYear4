using NUnit.Framework;
using UnityEngine;

public class NuggetMeshTests
{
    [Test]
    public void Build_MakesAFlatShadedMeshWithNormalsAndSaneCounts()
    {
        Mesh mesh = NuggetMesh.Build(7);
        Assert.Greater(mesh.vertexCount, 100, "lumpy, not a box");
        Assert.Less(mesh.vertexCount, 3000, "still low-poly");
        Assert.AreEqual(mesh.vertexCount, mesh.normals.Length, "every point has a normal");
        Assert.AreEqual(0, mesh.triangles.Length % 3);
        Assert.AreEqual(mesh.vertexCount, mesh.triangles.Length, "split per face: one point per triangle corner");
        foreach (Vector3 normal in mesh.normals)
            Assert.AreEqual(1f, normal.magnitude, 0.01f);
    }

    [Test]
    public void Build_LongestSideIsTheIntendedSizeAndCentred()
    {
        Mesh mesh = NuggetMesh.Build(3);
        Vector3 size = mesh.bounds.size;
        Assert.AreEqual(NuggetMesh.LONGEST_SIDE, Mathf.Max(size.x, Mathf.Max(size.y, size.z)), 0.001f);
        Assert.Less(mesh.bounds.center.magnitude, 0.001f);
        Assert.Less(size.y, size.x + size.z, "flattened, not a tall spike");
    }

    [Test]
    public void Build_SameSeedSameNugget_OtherSeedDiffers()
    {
        Assert.AreEqual(NuggetMesh.Build(5).vertices, NuggetMesh.Build(5).vertices);
        Assert.AreNotEqual(NuggetMesh.Build(5).vertices, NuggetMesh.Build(6).vertices);
    }

    [Test]
    public void Build_NormalsFaceOutwardsFromTheCentre()
    {
        Mesh mesh = NuggetMesh.Build(1);
        Vector3[] vertices = mesh.vertices, normals = mesh.normals;
        int outward = 0;
        for (int i = 0; i < vertices.Length; i++)
            if (Vector3.Dot(vertices[i], normals[i]) > 0f)
                outward++;
        Assert.Greater(outward, vertices.Length * 0.6f);
    }
}
