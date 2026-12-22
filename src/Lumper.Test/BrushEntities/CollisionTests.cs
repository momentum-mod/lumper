namespace Lumper.Test.BrushEntities;

using System.Globalization;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// Whether random points and boxes are inside each test trigger, asked of Lumper's model, vbsp's and the exported
/// solids themselves. All three must agree. Samples are mostly near the surface, where mistakes show.
/// </summary>
[TestFixture]
public class CollisionTests
{
    private const int PointsPerModel = 10_000;
    private const int BoxesPerModel = 2_000;

    // Closer to the surface than this, float rounding and planes snapped to the map's may decide
    private const double Margin = 0.05;

    // TF2, CS:GO and Momentum players, standing
    private static readonly Vec3d[] PlayerExtents = [new(24, 24, 41), new(16, 16, 36), new(16, 16, 31)];

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [OneTimeTearDown]
    public void DisposeMaps()
    {
        GoldenMaps.Dispose();
    }

    [TestCaseSource(nameof(Maps))]
    public void PointsMatch(TriggerMakerMap map)
    {
        List<string> problems = [];
        int inside = 0;
        int outside = 0;
        foreach (Subject t in Subjects(map))
        {
            var random = new Random(1);
            int insideBefore = inside;
            int outsideBefore = outside;
            for (int i = 0; i < PointsPerModel; i++)
            {
                Vec3d point = t.PointNear(random);
                double gap = t.Solids.Min(s => s.PointGap(point));
                if (Math.Abs(gap) < Margin)
                    continue;

                int ours = t.Ours.PointContents((point - t.OurOrigin).ToVector3());
                int vbsp = t.Vbsp.PointContents((point - t.VbspOrigin).ToVector3());
                bool found = ours != 0;
                if (ours != vbsp || found != (gap < 0))
                    problems.Add($"{t.Name}: contents at {point} are {ours:x}, vbsp's {vbsp:x}, gap {gap:g3}");

                _ = gap < 0 ? inside++ : outside++;
            }

            if (inside == insideBefore || outside == outsideBefore)
                problems.Add($"{t.Name}: every point was on the same side, nothing was tested");
        }

        Report(problems, $"{map.Game}: {inside} points inside, {outside} outside");
    }

    [TestCaseSource(nameof(Maps))]
    public void BoxesMatch(TriggerMakerMap map)
    {
        List<string> problems = [];
        int touching = 0;
        int clear = 0;
        int byBevel = 0;
        foreach (Subject t in Subjects(map))
        {
            var random = new Random(2);
            int touchingBefore = touching;
            int clearBefore = clear;
            for (int i = 0; i < BoxesPerModel; i++)
            {
                (Vec3d centre, Vec3d extents) = t.BoxNear(random, i);
                double gap = t.Solids.Min(s => s.BoxGap(centre, extents));
                if (Math.Abs(gap) < Margin)
                    continue;

                bool ours = t.Ours.BoxTouches((centre - t.OurOrigin).ToVector3(), extents.ToVector3());
                bool vbsp = t.Vbsp.BoxTouches((centre - t.VbspOrigin).ToVector3(), extents.ToVector3());
                if (ours != vbsp || ours != (gap < 0))
                    problems.Add($"{t.Name}: box at {centre} by {extents}: {ours}, vbsp's {vbsp}, gap {gap:g3}");

                _ = gap < 0 ? touching++ : clear++;
                if (gap > 0 && t.Solids.Any(s => s.BoxGapWithoutBevels(centre, extents) < -Margin))
                    byBevel++;
            }

            if (touching == touchingBefore || clear == clearBefore)
                problems.Add($"{t.Name}: every box had the same answer, nothing was tested");
        }

        Report(problems, $"{map.Game}: {touching} boxes touching, {clear} clear, {byBevel} of them only by a bevel");
        Assert.That(byBevel, Is.GreaterThan(500));
    }

    // Counts per trigger first: NUnit only prints the start of a long list
    private static void Report(List<string> problems, string summary)
    {
        TestContext.Out.WriteLine(summary);
        foreach (IGrouping<string, string> trigger in problems.GroupBy(p => p.Split(':')[0]))
            TestContext.Out.WriteLine($"{trigger.Key}: {trigger.Count()} problems, first: {trigger.First()}");

        Assert.That(problems, Is.Empty);
    }

    private static IEnumerable<Subject> Subjects(TriggerMakerMap map)
    {
        GoldenPair pair = GoldenMaps.For(map);
        return pair.Triggers.Select(t => new Subject(
            t.Name,
            new CollisionModel(pair.Ours.Snapshot, t.OurModel),
            Origin(t.OurEntity),
            new CollisionModel(pair.Vbsp.Snapshot, t.VbspModel),
            Origin(t.VbspEntity),
            [.. t.Export.Solids.Where(s => !s.IsOriginBrush).Select(s => new ConvexSolid(s))]
        ));
    }

    private static Vec3d Origin(Entity entity)
    {
        double[] xyz =
        [
            .. entity
                .Properties.Single(p => p.Key == "origin")
                .ValueString.Split(' ')
                .Select(v => double.Parse(v, CultureInfo.InvariantCulture)),
        ];
        return new Vec3d(xyz[0], xyz[1], xyz[2]);
    }

    /// <summary>A trigger to sample. Models are relative to their entity's origin, solids and samples aren't.</summary>
    private sealed record Subject(
        string Name,
        CollisionModel Ours,
        Vec3d OurOrigin,
        CollisionModel Vbsp,
        Vec3d VbspOrigin,
        List<ConvexSolid> Solids
    )
    {
        private Vec3d Centre { get; } =
            Solids.SelectMany(s => s.Vertices).Aggregate((a, b) => a + b) / Solids.Sum(s => s.Vertices.Count);

        /// <summary>
        /// Within a few units of a point between two or three of a solid's corners: on an edge or face, or inside.
        /// </summary>
        public Vec3d PointNear(Random random)
        {
            ConvexSolid solid = Solids[random.Next(Solids.Count)];
            Vec3d a = Corner(solid, random);
            Vec3d b = Corner(solid, random);
            Vec3d c = Corner(solid, random);
            double u = random.NextDouble();
            double v = random.NextDouble() < 0.5 ? 0 : random.NextDouble();
            return a + ((b - a) * u) + ((c - a) * v * (1 - u)) + Offset(random, 4);
        }

        /// <summary>A box, player sized or random, with one of its corners, edges or faces near the solid.</summary>
        public (Vec3d Centre, Vec3d Extents) BoxNear(Random random, int index)
        {
            Vec3d extents =
                index % 2 == 0
                    ? PlayerExtents[index / 2 % PlayerExtents.Length]
                    : new Vec3d(
                        1 + (random.NextDouble() * 63),
                        1 + (random.NextDouble() * 63),
                        1 + (random.NextDouble() * 63)
                    );
            Vec3d near = PointNear(random);
            Vec3d outwards = near - Centre;
            var towards = new Vec3d(
                Side(random, outwards.X) * extents.X,
                Side(random, outwards.Y) * extents.Y,
                Side(random, outwards.Z) * extents.Z
            );
            return (near + towards, extents);
        }

        private static Vec3d Corner(ConvexSolid solid, Random random)
        {
            return solid.Vertices[random.Next(solid.Vertices.Count)];
        }

        private static Vec3d Offset(Random random, double size)
        {
            return new Vec3d(
                ((random.NextDouble() * 2) - 1) * size,
                ((random.NextDouble() * 2) - 1) * size,
                ((random.NextDouble() * 2) - 1) * size
            );
        }

        // Mostly the outward end, so that the box is beside the solid, otherwise anywhere in between
        private static double Side(Random random, double outwards)
        {
            return random.NextDouble() < 0.8 ? Math.Sign(outwards) : (random.NextDouble() * 2) - 1;
        }
    }
}
