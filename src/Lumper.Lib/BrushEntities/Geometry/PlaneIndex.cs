namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;

/// <summary>
/// Planes numbered the way vbsp numbers them: every plane is stored with its flip as a pair (even index, odd
/// index), and a plane within vbsp's epsilons of a stored one is that plane.
///
/// A new pair starts with the plane it was asked for, except that an axial pair always starts with the plane
/// facing the positive axis. A tree node always uses the even plane of its pair.
///
/// When several stored planes are within the epsilons, the lowest index wins, which prefers planes the map
/// already had. (vbsp's own choice depends on its hash table and differs between compilers.)
/// </summary>
/// <param name="storeAsFloat">Round new planes to floats, as a map stores them and vbsp keeps them</param>
public sealed class PlaneIndex(bool storeAsFloat = false)
{
    private readonly List<PlaneD> _planes = [];

    // Plane indices by whole-unit distance; ascending in each bucket
    private readonly Dictionary<long, List<int>> _buckets = [];

    /// <summary>Start from planes that are already numbered, such as a map's plane lump.</summary>
    /// <param name="planes">Planes in pairs: each even plane followed by its flip</param>
    /// <param name="storeAsFloat">Round new planes to floats, as a map stores them and vbsp keeps them</param>
    public PlaneIndex(IEnumerable<PlaneD> planes, bool storeAsFloat = false)
        : this(storeAsFloat)
    {
        foreach (PlaneD plane in planes)
            Store(plane);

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
    /// <remarks>The plane is snapped first.</remarks>
    public int Find(PlaneD plane)
    {
        PlaneD snapped = PlaneSnap.SnapPlane(plane);
        return Lookup(snapped) ?? Add(snapped);
    }

    /// <summary>The index of a stored plane matching a plane (after snapping), without adding one.</summary>
    public bool TryFind(PlaneD plane, out int index)
    {
        int? found = Lookup(PlaneSnap.SnapPlane(plane));
        index = found ?? -1;
        return found is not null;
    }

    /// <summary>
    /// The stored plane matching a plane, or the plane snapped if none does; what vbsp would use for it.
    /// </summary>
    public PlaneD Resolve(PlaneD plane)
    {
        PlaneD snapped = PlaneSnap.SnapPlane(plane);
        return Lookup(snapped) is { } index ? _planes[index] : snapped;
    }

    private int? Lookup(PlaneD plane)
    {
        // Distances within the epsilon are at most one bucket apart
        long bucket = Bucket(plane.Dist);
        int? best = null;
        for (long b = bucket - 1; b <= bucket + 1; b++)
        {
            if (!_buckets.TryGetValue(b, out List<int>? indices))
                continue;

            foreach (int i in indices)
            {
                if (best is not null && i >= best)
                    break;
                if (PlaneSnap.AreEqual(_planes[i], plane))
                {
                    best = i;
                    break;
                }
            }
        }

        return best;
    }

    private int Add(PlaneD plane)
    {
        if (plane.Normal.Length() < 0.5)
            throw new ArgumentException($"Plane {plane} has no direction", nameof(plane));

        if (storeAsFloat)
        {
            plane = new PlaneD(
                new Vec3d((float)plane.Normal.X, (float)plane.Normal.Y, (float)plane.Normal.Z),
                (float)plane.Dist
            );
        }

        int index = _planes.Count;
        if (IsAxial(plane) && (plane.Normal.X < 0 || plane.Normal.Y < 0 || plane.Normal.Z < 0))
        {
            Store(-plane);
            Store(plane);
            return index + 1;
        }

        Store(plane);
        Store(-plane);
        return index;
    }

    private void Store(PlaneD plane)
    {
        long bucket = Bucket(plane.Dist);
        if (!_buckets.TryGetValue(bucket, out List<int>? indices))
        {
            indices = [];
            _buckets[bucket] = indices;
        }

        indices.Add(_planes.Count);
        _planes.Add(plane);
    }

    private static long Bucket(double dist)
    {
        return (long)Math.Floor(dist);
    }
}
