namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Geometry;

[TestFixture]
public class GeometryMathTests
{
    private const double Tolerance = 1e-9;

    // The sides of a 64-unit box at the origin, as Hammer writes them
    private static readonly Vec3d[][] BoxSidePoints =
    [
        [new(0, 0, 64), new(0, 64, 64), new(64, 64, 64)],
        [new(0, 64, 0), new(0, 0, 0), new(64, 0, 0)],
        [new(0, 0, 0), new(0, 64, 0), new(0, 64, 64)],
        [new(64, 64, 0), new(64, 0, 0), new(64, 0, 64)],
        [new(64, 0, 0), new(0, 0, 0), new(0, 0, 64)],
        [new(0, 64, 0), new(64, 64, 0), new(64, 64, 64)],
    ];

    private static readonly double[] BoxDists = [64, 0, 0, 64, 0, 64];

    private static readonly Vec3d[] BoxNormals =
    [
        new(0, 0, 1),
        new(0, 0, -1),
        new(-1, 0, 0),
        new(1, 0, 0),
        new(0, -1, 0),
        new(0, 1, 0),
    ];

    [Test]
    public void VectorArithmetic()
    {
        var a = new Vec3d(1, 2, 3);
        var b = new Vec3d(-4, 5, 0.5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(a + b, Is.EqualTo(new Vec3d(-3, 7, 3.5)));
            Assert.That(a - b, Is.EqualTo(new Vec3d(5, -3, 2.5)));
            Assert.That(-a, Is.EqualTo(new Vec3d(-1, -2, -3)));
            Assert.That(a * 2, Is.EqualTo(new Vec3d(2, 4, 6)));
            Assert.That(2 * a, Is.EqualTo(new Vec3d(2, 4, 6)));
            Assert.That(a / 2, Is.EqualTo(new Vec3d(0.5, 1, 1.5)));
            Assert.That(Vec3d.Dot(a, b), Is.EqualTo(7.5));
            Assert.That(Vec3d.Cross(new Vec3d(1, 0, 0), new Vec3d(0, 1, 0)), Is.EqualTo(new Vec3d(0, 0, 1)));
            Assert.That(Vec3d.Cross(a, b), Is.EqualTo(new Vec3d(-14, -12.5, 13)));
            Assert.That(Vec3d.Min(a, b), Is.EqualTo(new Vec3d(-4, 2, 0.5)));
            Assert.That(Vec3d.Max(a, b), Is.EqualTo(new Vec3d(1, 5, 3)));
            Assert.That((a[0], a[1], a[2]), Is.EqualTo((1.0, 2.0, 3.0)));
            Assert.That(() => a[3], Throws.InstanceOf<ArgumentOutOfRangeException>());
        }
    }

    [Test]
    public void VectorLengthAndNormalize()
    {
        var v = new Vec3d(3, 0, 4);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(v.LengthSquared(), Is.EqualTo(25));
            Assert.That(v.Length(), Is.EqualTo(5));
            Assert.That(v.Normalize(), Is.EqualTo(new Vec3d(0.6, 0, 0.8)));
            Assert.That(Vec3d.Zero.Normalize(), Is.EqualTo(Vec3d.Zero));
        }
    }

    [Test]
    public void VectorConvertsToFloats()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new Vec3d(1.5, -2, 1.0 / 3).ToVector3(), Is.EqualTo(new Vector3(1.5f, -2, 1f / 3)));
            Assert.That(Vec3d.FromVector3(new Vector3(0.1f, 2, 3)).X, Is.EqualTo((double)0.1f));
        }
    }

    [Test]
    [SetCulture("pl-PL")]
    public void VectorToStringIgnoresCulture()
    {
        Assert.That(new Vec3d(1.5, -2, 0.25).ToString(), Is.EqualTo("(1.5 -2 0.25)"));
    }

    [Test]
    public void PlaneFromHammerPointsFacesOut()
    {
        PlaneD?[] planes = [.. BoxSidePoints.Select(p => PlaneD.FromPoints(p[0], p[1], p[2]))];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(planes.Select(p => p!.Value.Normal), Is.EqualTo(BoxNormals));
            Assert.That(planes.Select(p => p!.Value.Dist), Is.EqualTo(BoxDists));
        }
    }

    [Test]
    public void PlaneFromCollinearPointsIsNull()
    {
        Assert.That(PlaneD.FromPoints(new Vec3d(0, 0, 0), new Vec3d(1, 1, 1), new Vec3d(3, 3, 3)), Is.Null);
    }

    [Test]
    public void PlaneOperations()
    {
        var plane = new PlaneD(new Vec3d(0, 0, 1), 64);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plane.DistanceTo(new Vec3d(5, 5, 70)), Is.EqualTo(6));
            Assert.That(plane.DistanceTo(new Vec3d(5, 5, 60)), Is.EqualTo(-4));
            Assert.That(-plane, Is.EqualTo(new PlaneD(new Vec3d(0, 0, -1), -64)));
            Assert.That(plane.Translate(new Vec3d(100, 100, -16)), Is.EqualTo(new PlaneD(new Vec3d(0, 0, 1), 48)));
        }
    }

    private static IEnumerable<PlaneD> BasePlanes()
    {
        yield return new PlaneD(new Vec3d(0, 0, 1), 64);
        yield return new PlaneD(new Vec3d(-1, 0, 0), 100);
        yield return new PlaneD(new Vec3d(0, 1, 0), -3000);
        yield return new PlaneD(new Vec3d(1, 1, 0).Normalize(), 50);
        yield return new PlaneD(new Vec3d(0.2, -0.5, 0.8).Normalize(), -1234.5);
        yield return new PlaneD(new Vec3d(-0.7, 0.7, -0.14).Normalize(), 16000);
    }

    [TestCaseSource(nameof(BasePlanes))]
    public void BaseWindingLiesOnPlaneFacingIt(PlaneD plane)
    {
        var w = Winding.ForPlane(plane);
        PlaneD wound = PlaneD.FromPoints(w[0], w[1], w[2])!.Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(w.Count, Is.EqualTo(4));
            Assert.That(w.Points.Select(plane.DistanceTo), Has.All.InRange(-1e-6, 1e-6));
            Assert.That((wound.Normal - plane.Normal).Length(), Is.LessThan(Tolerance));
            Assert.That((w.Centre() - (plane.Normal * plane.Dist)).Length(), Is.LessThan(1e-6));
            Assert.That((w[1] - w[0]).Length(), Is.EqualTo(2 * Winding.BaseSize).Within(1e-6));
            Assert.That(w.Area(), Is.EqualTo(4 * Winding.BaseSize * Winding.BaseSize).Within(1));
        }
    }

    [Test]
    public void ClipsOnAxialPlaneExactly()
    {
        Winding square = Square(0, 64);

        (Winding? front, Winding? back) = square.Clip(new PlaneD(new Vec3d(1, 0, 0), 16), Winding.BrushClipEpsilon);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                front!.Points,
                Is.EqualTo(new Vec3d[] { new(16, 64, 0), new(64, 64, 0), new(64, 0, 0), new(16, 0, 0) })
            );
            Assert.That(
                back!.Points,
                Is.EqualTo(new Vec3d[] { new(0, 0, 0), new(0, 64, 0), new(16, 64, 0), new(16, 0, 0) })
            );
        }
    }

    [Test]
    public void ClipsOnSlopedPlane()
    {
        // x + y = 64, through two corners of the square
        var plane = new PlaneD(new Vec3d(1, 1, 0).Normalize(), 64 / Math.Sqrt(2));

        (Winding? front, Winding? back) = Square(0, 64).Clip(plane, Winding.BrushClipEpsilon);

        using (Assert.EnterMultipleScope())
        {
            // The corners on the plane are kept on both sides without adding split points
            Assert.That(front!.Count, Is.EqualTo(3));
            Assert.That(back!.Count, Is.EqualTo(3));
            Assert.That(front.Area(), Is.EqualTo(2048).Within(Tolerance));
            Assert.That(back.Area(), Is.EqualTo(2048).Within(Tolerance));
        }
    }

    [Test]
    public void SplitPointInterpolatesOnNonAxialPlanes()
    {
        // x + y = 32 cuts the edges x = 0 and y = 0 at 32
        var plane = new PlaneD(new Vec3d(1, 1, 0).Normalize(), 32 / Math.Sqrt(2));

        Winding back = Square(0, 64).Clip(plane, 0).Back!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(back.Count, Is.EqualTo(3));
            Assert.That((back[0] - new Vec3d(0, 0, 0)).Length(), Is.LessThan(Tolerance));
            Assert.That((back[1] - new Vec3d(0, 32, 0)).Length(), Is.LessThan(Tolerance));
            Assert.That((back[2] - new Vec3d(32, 0, 0)).Length(), Is.LessThan(Tolerance));
        }
    }

    [Test]
    public void PointsWithinEpsilonCountAsOnThePlane()
    {
        // x = 63.995 is within 0.01 of the right edge, so the square doesn't reach past it
        var plane = new PlaneD(new Vec3d(1, 0, 0), 63.995);
        Winding square = Square(0, 64);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(square.Clip(plane, Winding.BrushClipEpsilon), Is.EqualTo((null as Winding, square)));
            Assert.That(square.Chop(plane, Winding.BrushClipEpsilon), Is.Null);
            Assert.That(square.Chop(-plane, Winding.BrushClipEpsilon), Is.SameAs(square));
            Assert.That(square.Clip(plane, 0).Front!.Count, Is.EqualTo(4));
        }
    }

    [Test]
    public void WindingInThePlane()
    {
        Winding square = Square(0, 64);
        var plane = new PlaneD(new Vec3d(0, 0, 1), 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(square.Clip(plane, 0), Is.EqualTo((null as Winding, square)));
            Assert.That(square.Chop(plane, 0), Is.Null);
        }
    }

    [Test]
    public void ChopKeepsFront()
    {
        var plane = new PlaneD(new Vec3d(0, -1, 0), -48);
        Winding square = Square(0, 64);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(square.Chop(plane, 0)!.Points, Is.EqualTo(square.Clip(plane, 0).Front!.Points));
            Assert.That(square.Chop(plane, 0)!.Area(), Is.EqualTo(48 * 64));
            Assert.That(square.Chop(new PlaneD(new Vec3d(0, 0, 1), 10), 0), Is.Null);
            Assert.That(square.Chop(new PlaneD(new Vec3d(0, 0, 1), -10), 0), Is.SameAs(square));
        }
    }

    [Test]
    public void ChoppingBaseWindingsMakesABox()
    {
        // As vbsp makes brush side polygons: each side's base winding, chopped by every other side facing inward
        PlaneD[] planes = [.. BoxSidePoints.Select(p => PlaneD.FromPoints(p[0], p[1], p[2])!.Value)];

        for (int i = 0; i < planes.Length; i++)
        {
            var w = Winding.ForPlane(planes[i]);
            for (int j = 0; j < planes.Length && w is not null; j++)
            {
                if (i != j)
                    w = w.Chop(-planes[j], Winding.BrushClipEpsilon);
            }

            (Vec3d mins, Vec3d maxs) = w!.Bounds();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(w.Count, Is.EqualTo(4));
                Assert.That(w.Area(), Is.EqualTo(64 * 64));
                Assert.That(Vec3d.Min(mins, Vec3d.Zero), Is.EqualTo(Vec3d.Zero));
                Assert.That(Vec3d.Max(maxs, new Vec3d(64, 64, 64)), Is.EqualTo(new Vec3d(64, 64, 64)));
                Assert.That(PlaneD.FromPoints(w[0], w[1], w[2])!.Value.Normal, Is.EqualTo(planes[i].Normal));
            }
        }
    }

    [Test]
    public void AreaBoundsCentre()
    {
        var triangle = new Winding([new Vec3d(0, 0, 5), new Vec3d(0, 10, 5), new Vec3d(4, 0, 5)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(triangle.Area(), Is.EqualTo(20));
            Assert.That(triangle.Bounds(), Is.EqualTo((new Vec3d(0, 0, 5), new Vec3d(4, 10, 5))));
            Assert.That(triangle.Centre(), Is.EqualTo(new Vec3d(4.0 / 3, 10.0 / 3, 5)));
            Assert.That(() => new Winding([]).Bounds(), Throws.InvalidOperationException);
            Assert.That(() => new Winding([]).Centre(), Throws.InvalidOperationException);
        }
    }

    [Test]
    public void TranslateAndReverse()
    {
        Winding square = Square(0, 64);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(square.Translate(new Vec3d(1, 2, 3))[2], Is.EqualTo(new Vec3d(65, 66, 3)));
            Assert.That(square.Reverse().Points, Is.EqualTo(square.Points.Reverse()));
            Assert.That(
                PlaneD.FromPoints(square[0], square[1], square[2])!.Value.Normal,
                Is.EqualTo(
                    -PlaneD.FromPoints(square.Reverse()[0], square.Reverse()[1], square.Reverse()[2])!.Value.Normal
                )
            );
        }
    }

    // Square in the z = 0 plane, clockwise seen from above
    private static Winding Square(double min, double max)
    {
        return new Winding(
            [new Vec3d(min, min, 0), new Vec3d(min, max, 0), new Vec3d(max, max, 0), new Vec3d(max, min, 0)]
        );
    }
}
