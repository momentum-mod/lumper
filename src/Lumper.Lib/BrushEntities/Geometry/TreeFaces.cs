namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// A brush entity's faces, made from the tree's portals the way vbsp makes a submodel's.
///
/// A portal between leaves of different contents shows the brush side it lies on: the side on the same plane
/// if there is one, otherwise the side closest to it. Each such portal seen from a leaf that isn't solid becomes
/// a face, facing into that leaf, on the node the portal is on. That's why touching brushes have no faces between
/// them: the portal there has solid on both sides. Faces on a node that share a texinfo and an edge are merged
/// when the result is still convex. Nodraw sides take part, then make no faces.
///
/// vbsp also fixes T-junctions by adding vertices where an edge meets another face's corner; this doesn't.
/// </summary>
internal static class TreeFaces
{
    private const int ContentsWindow = 0x2;
    private const int ContentsGrate = 0x8;

    // The highest contents bit that's visible (CONTENTS_OPAQUE)
    private const int LastVisibleContents = 0x80;

    // Points this close are the same when looking for a shared edge
    private const double EqualEpsilon = 0.001;

    // A corner this close to straight is dropped when merging
    private const double ContinuousEpsilon = 0.001;

    /// <param name="tree">The tree, with portals</param>
    /// <param name="brushes">The entity's brushes</param>
    /// <param name="sidePlanes">Plane numbers of every side of every brush</param>
    /// <param name="planes">Plane numbering</param>
    public static void Build(SubmodelTree tree, IReadOnlyList<TreeBrush> brushes, int[][] sidePlanes, PlaneIndex planes)
    {
        var context = new Context(brushes, sidePlanes, planes);
        FindPortalSides(context, tree.Root);
        MakeFaces(context, tree.Root);
    }

    private sealed record Context(IReadOnlyList<TreeBrush> Brushes, int[][] SidePlanes, PlaneIndex Planes);

    // The side of the strongest contents present: solid before window, and so on
    private static int VisibleContents(int contents)
    {
        for (int bit = 1; bit <= LastVisibleContents; bit <<= 1)
        {
            if ((contents & bit) != 0)
                return bit;
        }

        return 0;
    }

    // For every portal of a leaf with contents, the brush side it shows
    private static void FindPortalSides(Context context, TreeElement element)
    {
        if (element is TreeNode node)
        {
            FindPortalSides(context, node.Front);
            FindPortalSides(context, node.Back);
            return;
        }

        var leaf = (TreeLeaf)element;
        if (leaf.Contents == 0)
            return;

        foreach (Portal portal in leaf.Portals)
        {
            if (portal.OnNode is null || portal.SideFound)
                continue;

            FindPortalSide(context, portal);
        }
    }

    private static void FindPortalSide(Context context, Portal portal)
    {
        int visible = VisibleContents(Contents(portal.Front) ^ Contents(portal.Back));
        if (visible == 0)
            return;

        int planeNum = portal.OnNode!.PlaneNum;
        (int Brush, int Side)? best = null;
        double bestDist = 1000000;

        foreach (TreeElement element in (TreeElement[])[portal.Front, portal.Back])
        {
            if (element is not TreeLeaf leaf)
                continue;

            foreach (BspBrush fragment in leaf.Fragments)
            {
                TreeBrush brush = context.Brushes[fragment.Original];
                if ((brush.Contents & visible) == 0)
                    continue;

                for (int i = 0; i < brush.Brush.Sides.Count; i++)
                {
                    if (brush.Brush.Sides[i].IsBevel)
                        continue;

                    int sidePlane = context.SidePlanes[fragment.Original][i];
                    if ((sidePlane & ~1) == planeNum)
                    {
                        portal.Side = (fragment.Original, i);
                        portal.SideFound = true;
                        return;
                    }

                    // Sum of the portal's points' distances to the side's plane, stopping once it's no better
                    PlaneD plane = context.Planes[sidePlane & ~1];
                    double dist = 0;
                    foreach (Vec3d point in portal.Winding.Points)
                    {
                        dist += Math.Abs(plane.DistanceTo(point));
                        if (dist > bestDist)
                            break;
                    }

                    if (dist < bestDist)
                    {
                        best = (fragment.Original, i);
                        bestDist = dist;
                    }
                }
            }
        }

        portal.Side = best;
        portal.SideFound = true;
    }

    private static int Contents(TreeElement element)
    {
        return element is TreeLeaf leaf ? leaf.Contents : 0;
    }

    private static void MakeFaces(Context context, TreeElement element)
    {
        if (element is TreeNode node)
        {
            MakeFaces(context, node.Front);
            MakeFaces(context, node.Back);
            MergeFaces(context, node);
            node.Faces = [.. node.FaceList.Where(f => !f.Merged && !f.NoDraw && f.Winding.Count >= 3)];
            return;
        }

        var leaf = (TreeLeaf)element;
        if ((leaf.Contents & SubmodelTreeBuilder.ContentsSolid) != 0)
            return;

        foreach (Portal portal in leaf.Portals)
        {
            bool fromBack = portal.Back == leaf;
            if (FaceFromPortal(context, portal, fromBack) is { } face)
                portal.OnNode!.FaceList.Insert(0, face);
        }
    }

    // The face a portal makes, seen from the leaf on one side, or null
    private static TreeFace? FaceFromPortal(Context context, Portal portal, bool fromBack)
    {
        if (portal.Side is not (int brushIndex, int sideIndex))
            return null;

        TreeElement near = fromBack ? portal.Back : portal.Front;
        TreeElement far = fromBack ? portal.Front : portal.Back;
        int nearContents = Contents(near);
        int delta = VisibleContents(Contents(far) ^ nearContents);

        // The inside of a window or grate isn't drawn
        if (
            ((nearContents & ContentsWindow) != 0 && delta == ContentsWindow)
            || ((nearContents & ContentsGrate) != 0 && delta == ContentsGrate)
        )
        {
            return null;
        }

        TreeBrush brush = context.Brushes[brushIndex];
        TreeSide surface = brush.Side(sideIndex);
        return new TreeFace
        {
            Winding = fromBack ? portal.Winding.Reverse() : portal.Winding,
            PlaneNum = context.SidePlanes[brushIndex][sideIndex],
            TexInfo = surface.TexInfo,
            Brush = brushIndex,
            Side = brush.Brush.Sides[sideIndex],
            Brushes = [brushIndex],
            NoDraw = surface.NoDraw,
            Contents = nearContents,
        };
    }

    // Merge faces on a node pairwise; each merged face goes to the end of the list so it's tried again
    private static void MergeFaces(Context context, TreeNode node)
    {
        List<TreeFace> faces = node.FaceList;
        for (int i = 0; i < faces.Count; i++)
        {
            TreeFace first = faces[i];
            if (first.Merged)
                continue;

            for (int j = 0; j < i; j++)
            {
                TreeFace second = faces[j];
                if (second.Merged)
                    continue;

                if (TryMerge(context, first, second) is not { } merged)
                    continue;

                faces.Add(merged);
                break;
            }
        }
    }

    private static TreeFace? TryMerge(Context context, TreeFace first, TreeFace second)
    {
        if (first.TexInfo != second.TexInfo || first.PlaneNum != second.PlaneNum || first.Contents != second.Contents)
            return null;

        Winding? winding = TryMergeWindings(first.Winding, second.Winding, context.Planes[first.PlaneNum].Normal);
        if (winding is null)
            return null;

        first.Merged = true;
        second.Merged = true;
        return new TreeFace
        {
            Winding = winding,
            PlaneNum = first.PlaneNum,
            TexInfo = first.TexInfo,
            Brush = first.Brush,
            Side = first.Side,
            Brushes = [.. first.Brushes.Concat(second.Brushes).Distinct()],
            NoDraw = first.NoDraw,
            Contents = first.Contents,
        };
    }

    // Join two polygons that share an edge (in opposite directions), if the result is convex. Corners that come
    // out straight are dropped.
    private static Winding? TryMergeWindings(Winding a, Winding b, Vec3d normal)
    {
        int i;
        int j = 0;
        bool found = false;
        for (i = 0; i < a.Count && !found; i++)
        {
            Vec3d p1 = a[i];
            Vec3d p2 = a[(i + 1) % a.Count];
            for (j = 0; j < b.Count; j++)
            {
                if (Same(p1, b[(j + 1) % b.Count]) && Same(p2, b[j]))
                {
                    found = true;
                    break;
                }
            }
        }

        if (!found)
            return null;

        i--;
        Vec3d shared1 = a[i];
        Vec3d shared2 = a[(i + 1) % a.Count];

        // Where the edges before and after the shared one meet across it
        Vec3d outward = Vec3d.Cross(normal, shared1 - a[(i + a.Count - 1) % a.Count]).Normalize();
        double dot = Vec3d.Dot(b[(j + 2) % b.Count] - shared1, outward);
        if (dot > ContinuousEpsilon)
            return null;
        bool keep1 = dot < -ContinuousEpsilon;

        outward = Vec3d.Cross(normal, a[(i + 2) % a.Count] - shared2).Normalize();
        dot = Vec3d.Dot(b[(j + b.Count - 1) % b.Count] - shared2, outward);
        if (dot > ContinuousEpsilon)
            return null;
        bool keep2 = dot < -ContinuousEpsilon;

        List<Vec3d> points = new(a.Count + b.Count);
        for (int k = (i + 1) % a.Count; k != i; k = (k + 1) % a.Count)
        {
            if (k == (i + 1) % a.Count && !keep2)
                continue;
            points.Add(a[k]);
        }

        for (int l = (j + 1) % b.Count; l != j; l = (l + 1) % b.Count)
        {
            if (l == (j + 1) % b.Count && !keep1)
                continue;
            points.Add(b[l]);
        }

        return new Winding(points);
    }

    private static bool Same(Vec3d a, Vec3d b)
    {
        return Math.Abs(a.X - b.X) <= EqualEpsilon
            && Math.Abs(a.Y - b.Y) <= EqualEpsilon
            && Math.Abs(a.Z - b.Z) <= EqualEpsilon;
    }
}
