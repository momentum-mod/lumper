namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>Export entities and solids built in code, for geometry tests.</summary>
public static class TestSolids
{
    public static ExportEntity Entity(Vec3d? origin, params ExportSolid[] solids)
    {
        var entity = new ExportEntity
        {
            ClassName = "trigger_multiple",
            TriggerMakerId = "test",
            Origin = origin,
            Line = 3,
        };
        entity.KeyValues.Add(new KeyValuePair<string, string>("targetname", "test"));
        entity.Solids.AddRange(solids);
        return entity;
    }

    // An axis-aligned box, sides in Hammer's order: top, bottom, -X, +X, -Y, +Y
    public static ExportSolid Box(
        double x0,
        double y0,
        double z0,
        double x1,
        double y1,
        double z1,
        string material = "TOOLS/TOOLSTRIGGER"
    )
    {
        var solid = new ExportSolid { Id = 1, Line = 5 };
        solid.Sides.AddRange(
            [
                Side(new Vec3d(x0, y0, z1), new Vec3d(x0, y1, z1), new Vec3d(x1, y1, z1), 1, material),
                Side(new Vec3d(x0, y1, z0), new Vec3d(x0, y0, z0), new Vec3d(x1, y0, z0), 2, material),
                Side(new Vec3d(x0, y0, z0), new Vec3d(x0, y1, z0), new Vec3d(x0, y1, z1), 3, material),
                Side(new Vec3d(x1, y1, z0), new Vec3d(x1, y0, z0), new Vec3d(x1, y0, z1), 4, material),
                Side(new Vec3d(x1, y0, z0), new Vec3d(x0, y0, z0), new Vec3d(x0, y0, z1), 5, material),
                Side(new Vec3d(x0, y1, z0), new Vec3d(x1, y1, z0), new Vec3d(x1, y1, z1), 6, material),
            ]
        );
        return solid;
    }

    public static ExportSide Side(Vec3d p0, Vec3d p1, Vec3d p2, int id, string material = "TOOLS/TOOLSTRIGGER")
    {
        return new ExportSide
        {
            Id = id,
            Points = [p0, p1, p2],
            Material = material,
            Line = 7,
        };
    }

    /// <summary>
    /// A solid with one side per plane. Each side's three points are on the plane, in Hammer's order (clockwise seen
    /// from the front).
    /// </summary>
    public static ExportSolid FromPlanes(params PlaneD[] planes)
    {
        var solid = new ExportSolid { Id = 1, Line = 5 };
        for (int i = 0; i < planes.Length; i++)
        {
            Vec3d normal = planes[i].Normal;
            Vec3d other = Math.Abs(normal.Z) < 0.9 ? new Vec3d(0, 0, 1) : new Vec3d(1, 0, 0);
            Vec3d u = Vec3d.Cross(normal, other).Normalize();
            var v = Vec3d.Cross(normal, u);
            Vec3d centre = normal * planes[i].Dist;

            // (p0 - p1) x (p2 - p1) = u x v = normal
            solid.Sides.Add(Side(centre + (u * 64), centre, centre + (v * 64), i + 1));
        }

        return solid;
    }
}
