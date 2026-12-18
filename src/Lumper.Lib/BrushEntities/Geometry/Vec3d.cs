namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Globalization;
using System.Numerics;

/// <summary>A double-precision 3D vector. Brush geometry is computed in doubles and written to the BSP as floats.</summary>
public readonly record struct Vec3d(double X, double Y, double Z)
{
    public static readonly Vec3d Zero = new(0, 0, 0);

    /// <summary>Component 0, 1 or 2 (X, Y, Z).</summary>
    public double this[int axis] =>
        axis switch
        {
            0 => X,
            1 => Y,
            2 => Z,
            _ => throw new ArgumentOutOfRangeException(nameof(axis), axis, "Axis must be 0, 1 or 2"),
        };

    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3d operator -(Vec3d a) => new(-a.X, -a.Y, -a.Z);

    public static Vec3d operator *(Vec3d a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);

    public static Vec3d operator *(double scale, Vec3d a) => a * scale;

    public static Vec3d operator /(Vec3d a, double divisor) => new(a.X / divisor, a.Y / divisor, a.Z / divisor);

    public static double Dot(Vec3d a, Vec3d b)
    {
        return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
    }

    public static Vec3d Cross(Vec3d a, Vec3d b)
    {
        return new Vec3d((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));
    }

    /// <summary>Component-wise minimum.</summary>
    public static Vec3d Min(Vec3d a, Vec3d b)
    {
        return new Vec3d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    }

    /// <summary>Component-wise maximum.</summary>
    public static Vec3d Max(Vec3d a, Vec3d b)
    {
        return new Vec3d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    }

    public double LengthSquared()
    {
        return Dot(this, this);
    }

    public double Length()
    {
        return Math.Sqrt(LengthSquared());
    }

    /// <summary>This vector scaled to length 1, or zero if it has no length.</summary>
    public Vec3d Normalize()
    {
        double length = Length();
        return length == 0 ? Zero : this / length;
    }

    public static Vec3d FromVector3(Vector3 v)
    {
        return new Vec3d(v.X, v.Y, v.Z);
    }

    /// <summary>Round to the floats written to the BSP.</summary>
    public Vector3 ToVector3()
    {
        return new Vector3((float)X, (float)Y, (float)Z);
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X} {Y} {Z})");
    }
}
