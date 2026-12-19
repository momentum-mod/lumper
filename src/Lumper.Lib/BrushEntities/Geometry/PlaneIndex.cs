namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;

/// <summary>
/// Planes numbered the way vbsp numbers them: every plane is stored with its flip as a pair (even index, odd
/// index), and a plane within vbsp's epsilons of a stored one is that plane.
///
/// A new pair starts with the plane it was asked for, except that an axial pair always starts with the plane
/// facing the positive axis. A tree node always uses the even plane of its pair.
/// </summary>
public sealed class PlaneIndex
{
    private readonly List<PlaneD> _planes = [];

    public PlaneIndex() { }

    /// <summary>Start from planes that are already numbered, such as a map's plane lump.</summary>
    /// <param name="planes">Planes in pairs: each even plane followed by its flip</param>
    public PlaneIndex(IEnumerable<PlaneD> planes)
    {
        _planes.AddRange(planes);
        if (_planes.Count % 2 != 0)
            throw new ArgumentException($"Planes come in pairs, got {_planes.Count}", nameof(planes));
    }

    public int Count => _planes.Count;

    public PlaneD this[int index] => _planes[index];

    /// <summary>Whether a plane's normal is along an axis, which vbsp's plane type marks (types 0 to 2).</summary>
    public static bool IsAxial(PlaneD plane)
    {
        return plane.Normal.X is 1 or -1 || plane.Normal.Y is 1 or -1 || plane.Normal.Z is 1 or -1;
    }

    /// <summary>The index of a plane, adding it and its flip if no stored plane matches.</summary>
    /// <remarks>The plane is snapped first. The first match in index order wins.</remarks>
    public int Find(PlaneD plane)
    {
        PlaneD snapped = PlaneSnap.SnapPlane(plane);
        for (int i = 0; i < _planes.Count; i++)
        {
            if (PlaneSnap.AreEqual(_planes[i], snapped))
                return i;
        }

        return Add(snapped);
    }

    private int Add(PlaneD plane)
    {
        if (plane.Normal.Length() < 0.5)
            throw new ArgumentException($"Plane {plane} has no direction", nameof(plane));

        int index = _planes.Count;
        if (IsAxial(plane) && (plane.Normal.X < 0 || plane.Normal.Y < 0 || plane.Normal.Z < 0))
        {
            _planes.Add(-plane);
            _planes.Add(plane);
            return index + 1;
        }

        _planes.Add(plane);
        _planes.Add(-plane);
        return index;
    }
}
