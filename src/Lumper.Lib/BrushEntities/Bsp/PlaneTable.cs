namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>
/// A map's planes for adding brush entities: the plane lump numbered as it is, and new planes appended in pairs
/// after it, stored as floats like the lump stores them. Looking a plane up finds the map's own plane when one
/// matches within vbsp's epsilons, so new geometry shares planes with the map as vbsp's output would.
/// </summary>
public sealed class PlaneTable
{
    private readonly int _maxPlanes;

    /// <param name="snapshot">The map's geometry; its plane lump must hold whole pairs</param>
    public PlaneTable(GeometrySnapshot snapshot)
    {
        LumpArray<DPlane> lump = snapshot.Planes;
        var planes = new List<PlaneD>(lump.Count);
        for (int i = 0; i < lump.Count; i++)
            planes.Add(new PlaneD(Vec3d.FromVector3(lump[i].Normal), lump[i].Dist));

        Index = new PlaneIndex(planes, storeAsFloat: true);
        FirstNew = lump.Count;
        _maxPlanes = snapshot.Format.Limits.Planes;
    }

    /// <summary>The numbering, for building geometry against.</summary>
    public PlaneIndex Index { get; }

    /// <summary>Index of the first plane that isn't in the map yet.</summary>
    public int FirstNew { get; }

    /// <summary>How many planes are new.</summary>
    public int NewCount => Index.Count - FirstNew;

    /// <summary>The index of a plane, adding it and its flip if the map doesn't have it.</summary>
    /// <exception cref="InvalidOperationException">The map would have more planes than its format allows</exception>
    public int Find(PlaneD plane)
    {
        int index = Index.Find(plane);
        CheckLimit();
        return index;
    }

    /// <summary>Throw if the planes added so far don't fit the map's format.</summary>
    /// <exception cref="InvalidOperationException">The map would have more planes than its format allows</exception>
    public void CheckLimit()
    {
        if (Index.Count > _maxPlanes)
        {
            throw new InvalidOperationException(
                $"The map would have {Index.Count} planes, more than the {_maxPlanes} its format allows"
            );
        }
    }

    /// <summary>The new planes as plane lump records, in order, to append to the lump.</summary>
    public IEnumerable<DPlane> NewRecords()
    {
        for (int i = FirstNew; i < Index.Count; i++)
        {
            PlaneD plane = Index[i];
            var normal = plane.Normal.ToVector3();
            yield return new DPlane(normal, (float)plane.Dist, BspIntegrityChecker.PlaneType(normal));
        }
    }
}
