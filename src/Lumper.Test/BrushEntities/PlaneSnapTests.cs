namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;

[TestFixture]
public class PlaneSnapTests
{
    [TestCase(2.5, 3)]
    [TestCase(-2.5, -2)]
    [TestCase(1.49, 1)]
    [TestCase(-0.5, 0)]
    [TestCase(-0.51, -1)]
    [TestCase(7, 7)]
    public void RoundIntRoundsHalfUp(double value, double expected)
    {
        Assert.That(PlaneSnap.RoundInt(value), Is.EqualTo(expected));
    }

    [TestCase(0.999995, 0.00316, 0, 1, 0, 0)]
    [TestCase(0, -0.999995, 0.00316, 0, -1, 0)]
    [TestCase(0.002, 0, -0.999998, 0, 0, -1)]
    [TestCase(0, 0, 1, 0, 0, 1)]
    public void SnapsNearlyAxialNormals(double x, double y, double z, double ex, double ey, double ez)
    {
        var normal = new Vec3d(x, y, z);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaneSnap.SnapVector(ref normal), Is.True);
            Assert.That(normal, Is.EqualTo(new Vec3d(ex, ey, ez)));
        }
    }

    [TestCase(0.99998, 0.0063, 0)] // 2e-5 off the axis
    [TestCase(0.6, 0.8, 0)]
    [TestCase(0.57735, 0.57735, 0.57735)]
    public void LeavesOtherNormals(double x, double y, double z)
    {
        var normal = new Vec3d(x, y, z);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaneSnap.SnapVector(ref normal), Is.False);
            Assert.That(normal, Is.EqualTo(new Vec3d(x, y, z)));
        }
    }

    [TestCase(63.995, 64)]
    [TestCase(-0.004, 0)]
    [TestCase(-100.009, -100)]
    [TestCase(63.98, 63.98)]
    [TestCase(12.5, 12.5)]
    public void RoundsDistNearIntegers(double dist, double expected)
    {
        var plane = new PlaneD(new Vec3d(0.6, 0.8, 0), dist);

        Assert.That(PlaneSnap.SnapPlane(plane), Is.EqualTo(new PlaneD(new Vec3d(0.6, 0.8, 0), expected)));
    }

    [Test]
    public void SnapPlaneWithoutPointsKeepsDist()
    {
        // Only the normal snaps; 63.99987 is then rounded as a distance near an integer
        var plane = new PlaneD(new Vec3d(0, -0.002, 0.999998), 63.99987);

        Assert.That(PlaneSnap.SnapPlane(plane), Is.EqualTo(new PlaneD(new Vec3d(0, 0, 1), 64)));
    }

    [Test]
    public void SnappedPlaneTurnsAroundCentroid()
    {
        // Rises 2 units over 1000, so the normal is (0, -0.002, 0.999998): close enough to snap to +Z.
        // The first point gives dist 63.99987, the centroid of the three gives 65.333...
        var p0 = new Vec3d(0, 0, 64);
        var p1 = new Vec3d(0, 1000, 66);
        var p2 = new Vec3d(1000, 1000, 66);

        PlaneD plane = PlaneD.FromPoints(p0, p1, p2)!.Value;
        PlaneD snapped = PlaneSnap.SnapPlane(plane, p0, p1, p2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plane.Dist, Is.EqualTo(63.99987).Within(1e-5));
            Assert.That(snapped.Normal, Is.EqualTo(new Vec3d(0, 0, 1)));
            Assert.That(snapped.Dist, Is.EqualTo(196.0 / 3).Within(1e-12));
            Assert.That(PlaneSnap.SnapPlane(plane, p0, p1, p2, snapAxialPlanes: true).Dist, Is.EqualTo(65));
        }
    }

    [Test]
    public void FromSidePoints()
    {
        using (Assert.EnterMultipleScope())
        {
            // A 3-4-5 slope 100 units behind the origin
            Assert.That(
                PlaneSnap.FromSidePoints(new Vec3d(60, 80, 0), new Vec3d(-20, 140, 0), new Vec3d(-20, 140, 64)),
                Is.EqualTo(new PlaneD(new Vec3d(-0.6, -0.8, 0), -100))
            );
            Assert.That(
                PlaneSnap.FromSidePoints(new Vec3d(0, 0, 64), new Vec3d(0, 64, 64), new Vec3d(64, 64, 64)),
                Is.EqualTo(new PlaneD(new Vec3d(0, 0, 1), 64))
            );
            Assert.That(PlaneSnap.FromSidePoints(new Vec3d(0, 0, 0), new Vec3d(1, 1, 1), new Vec3d(2, 2, 2)), Is.Null);
        }
    }

    [Test]
    public void ToLocalShiftsAndSnaps()
    {
        var plane = new PlaneD(new Vec3d(0.6, 0.8, 0), 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                PlaneSnap.ToLocal(plane, new Vec3d(50, 0, 999)),
                Is.EqualTo(new PlaneD(new Vec3d(0.6, 0.8, 0), 70))
            );
            Assert.That(
                PlaneSnap.ToLocal(plane, new Vec3d(0.005, 0.005, 0)),
                Is.EqualTo(new PlaneD(new Vec3d(0.6, 0.8, 0), 100))
            );
            Assert.That(PlaneSnap.ToLocal(plane, Vec3d.Zero), Is.EqualTo(plane));
        }
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    /// <summary>
    /// Every side plane of the test triggers, moved to its entity's local space, is in the plane lump vbsp wrote.
    /// Axial planes with integer distances match exactly, which is what snapping is for; the rest differ only by
    /// vbsp computing in floats.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspPlanes(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        LumpArray<DPlane> planes = GeometrySnapshot.Load(bsp).Planes;
        var exactPlanes = new HashSet<(Vector3, float)>();
        for (int i = 0; i < planes.Count; i++)
            _ = exactPlanes.Add((planes[i].Normal, planes[i].Dist));

        List<string> missing = [];
        int sides = 0;
        foreach (ExportEntity entity in TriggerConfigs.For(map).Entities)
        {
            foreach (ExportSide side in entity.Solids.Where(s => !s.IsOriginBrush).SelectMany(s => s.Sides))
            {
                sides++;
                PlaneD world = PlaneSnap.FromSidePoints(side.Points[0], side.Points[1], side.Points[2])!.Value;
                PlaneD local = PlaneSnap.ToLocal(world, entity.Origin!.Value);
                var normal = local.Normal.ToVector3();
                float dist = (float)local.Dist;

                bool snapped =
                    normal is { X: 0 or 1 or -1, Y: 0 or 1 or -1, Z: 0 or 1 or -1 } && dist == MathF.Round(dist);
                bool found = snapped
                    ? exactPlanes.Contains((normal, dist))
                    : Enumerable
                        .Range(0, planes.Count)
                        .Any(i =>
                            Vector3.Distance(planes[i].Normal, normal) < 2e-5 && Math.Abs(planes[i].Dist - dist) < 2e-4
                        );

                if (!found)
                    missing.Add($"{entity.Get("targetname")} side {side.Id}: {local}{(snapped ? " (exact)" : "")}");
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sides, Is.EqualTo(map.BspVersion == 25 ? 213 : 207));
            Assert.That(missing, Is.Empty);
        }
    }
}
