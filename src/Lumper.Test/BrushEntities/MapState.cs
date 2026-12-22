namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;

/// <summary>The map's lump objects and contents, to compare after a write that must not change it.</summary>
public sealed record MapState(
    Dictionary<BspLumpType, Lump<BspLumpType>> Lumps,
    int Entities,
    int TexInfos,
    int TexData,
    byte[] Planes,
    byte[] Faces,
    Dictionary<BspLumpType, byte[]> RawData
)
{
    public static MapState Of(BspFile bsp)
    {
        var s = GeometrySnapshot.Load(bsp);
        return new MapState(
            new Dictionary<BspLumpType, Lump<BspLumpType>>(bsp.Lumps),
            bsp.GetLump<EntityLump>()!.Data.Count,
            bsp.GetLump<TexInfoLump>()!.Data.Count,
            bsp.GetLump<TexDataLump>()!.Data.Count,
            s.Planes.ToArray(),
            s.Faces.ToArray(),
            bsp.Lumps.Values.OfType<RawLump<BspLumpType>>().ToDictionary(l => l.Type, l => l.Data)
        );
    }

    public void AssertUnchanged(BspFile bsp)
    {
        MapState now = Of(bsp);
        using (Assert.EnterMultipleScope())
        {
            foreach ((BspLumpType type, Lump<BspLumpType> lump) in Lumps)
                Assert.That(now.Lumps[type], Is.SameAs(lump), $"lump {type}");
            Assert.That(now.Entities, Is.EqualTo(Entities));
            Assert.That(now.TexInfos, Is.EqualTo(TexInfos));
            Assert.That(now.TexData, Is.EqualTo(TexData));
            Assert.That(now.Planes, Is.EqualTo(Planes));
            Assert.That(now.Faces, Is.EqualTo(Faces));

            // Editing a lump gives it a new array
            Assert.That(now.RawData.Keys, Is.EquivalentTo(RawData.Keys));
            foreach ((BspLumpType type, byte[] data) in RawData)
                Assert.That(now.RawData[type], Is.SameAs(data), $"lump {type}");
        }
    }
}
