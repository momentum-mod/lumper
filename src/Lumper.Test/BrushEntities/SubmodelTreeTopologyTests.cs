namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;

/// <summary>
/// Our trees against vbsp's for every test trigger, multi-brush cases included: the same nodes and leaves in the
/// same order, every node on the same plane (by number, with our planes numbered from the map's plane lump), and
/// every leaf with the same contents and brushes.
/// </summary>
[TestFixture]
public class SubmodelTreeTopologyTests
{
    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspTopology(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(bsp);
        PlaneIndex planes = VbspTrees.Planes(snapshot);
        int mapPlanes = planes.Count;
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        int elements = 0;

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            int model = 3 + e;
            SubmodelTree tree = VbspTrees.BuildOurs(snapshot, entities[e], model, planes);

            List<string> ours = [.. VbspTrees.Elements(tree).Select(Describe)];
            List<string> vbsp = Describe(snapshot, model);
            elements += vbsp.Count;

            int first = Enumerable
                .Range(0, Math.Min(ours.Count, vbsp.Count))
                .FirstOrDefault(i => ours[i] != vbsp[i], -1);
            if (first != -1 || ours.Count != vbsp.Count)
            {
                problems.Add(
                    $"{name}: {ours.Count} nodes and leaves, vbsp has {vbsp.Count}"
                        + (first == -1 ? "" : $"; element {first} is {ours[first]}, vbsp's is {vbsp[first]}")
                );
            }

            // Node planes are always ones the brushes already have, so none are new
            if (tree.Nodes.Any(n => n.PlaneNum >= mapPlanes))
                problems.Add($"{name}: a node plane isn't in the map's plane lump");
        }

        TestContext.Out.WriteLine($"{map.Game}: {entities.Count} trees, {elements} nodes and leaves compared");
        Assert.That(problems, Is.Empty);
    }

    private static string Describe(TreeElement element)
    {
        return element switch
        {
            TreeNode node => $"node on plane {node.PlaneNum}",
            TreeLeaf leaf => $"leaf {leaf.Contents:x} [{string.Join(",", leaf.Brushes)}]",
            _ => throw new ArgumentException("Unknown tree element", nameof(element)),
        };
    }

    // vbsp's model tree in write order; leaf brushes as indices into the model's brushes
    private static List<string> Describe(GeometrySnapshot s, int model)
    {
        List<uint> brushes = VbspTrees.Brushes(s, model);
        List<string> elements = [];
        void Walk(int index)
        {
            DNode node = s.Nodes[index];
            elements.Add($"node on plane {node.PlaneNum}");
            foreach (int child in (int[])[node.Child0, node.Child1])
            {
                if (child >= 0)
                {
                    Walk(child);
                    continue;
                }

                DLeaf leaf = s.Leafs[-(child + 1)];
                IEnumerable<int> leafBrushes = Enumerable
                    .Range(0, (int)leaf.NumLeafBrushes)
                    .Select(i => brushes.IndexOf(s.LeafBrushes[(int)(leaf.FirstLeafBrush + i)]));
                elements.Add($"leaf {leaf.Contents:x} [{string.Join(",", leafBrushes)}]");
            }
        }

        Walk(s.Models[model].HeadNode);
        return elements;
    }
}
