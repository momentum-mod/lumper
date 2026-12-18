namespace Lumper.Lib.BrushEntities.Export;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>
/// Brush entities read from a Trigger Maker export (a VMF subset), not yet checked for geometry or placed in a map.
/// Coordinates are in world space, as in Hammer.
/// </summary>
public sealed class BrushEntityExport
{
    public List<ExportEntity> Entities { get; } = [];

    /// <summary>Things that were skipped or changed, e.g. entities without solids.</summary>
    public List<ExportWarning> Warnings { get; } = [];
}

public readonly record struct ExportWarning(int Line, string Message)
{
    public override string ToString()
    {
        return $"Line {Line}: {Message}";
    }
}

public sealed class ExportEntity
{
    /// <summary>Key in the entity lump that marks entities made with the Trigger Maker.</summary>
    public const string TriggerMakerIdKey = "_trigger_maker";

    public required string ClassName { get; init; }

    /// <summary>
    /// Keyvalues to copy into the entity lump, in file order with duplicates kept. Excludes <c>id</c>,
    /// <c>origin</c>, <c>model</c>, <c>hammerid</c> and <see cref="TriggerMakerIdKey"/>, which the writer sets.
    /// </summary>
    public List<KeyValuePair<string, string>> KeyValues { get; } = [];

    /// <summary>Outputs from the <c>connections</c> block, in file order with duplicates kept.</summary>
    public List<ExportOutput> Outputs { get; } = [];

    public List<ExportSolid> Solids { get; } = [];

    /// <summary>The entity's <c>origin</c>, if given.</summary>
    public Vec3d? Origin { get; init; }

    /// <summary>The <see cref="TriggerMakerIdKey"/> value from the export, or a generated one.</summary>
    public required string TriggerMakerId { get; init; }

    /// <summary>Whether the export had no Trigger Maker id and one was generated.</summary>
    public bool TriggerMakerIdGenerated { get; init; }

    /// <summary>Line of the <c>entity</c> block.</summary>
    public int Line { get; init; }

    /// <summary>Value of the first keyvalue with this key, or null.</summary>
    public string? Get(string key)
    {
        foreach (KeyValuePair<string, string> kv in KeyValues)
        {
            if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }

        return null;
    }

    /// <summary>A name for messages: the targetname if there is one, the classname, and the line.</summary>
    public string Describe()
    {
        string? targetName = Get("targetname");
        return targetName is { Length: > 0 }
            ? $"{ClassName} '{targetName}' (line {Line})"
            : $"{ClassName} (line {Line})";
    }
}

/// <summary>An entity output, as in a VMF <c>connections</c> block: <c>"OnTrigger" "target,input,param,delay,times"</c>.</summary>
/// <param name="Separator">Separator the export used: ',' or ESC</param>
public sealed record ExportOutput(
    string Name,
    string Target,
    string Input,
    string Parameter,
    float Delay,
    int TimesToFire,
    char Separator,
    int Line
)
{
    public const char Esc = '\u001b';

    /// <summary>The value written to the entity lump, with the given separator.</summary>
    /// <exception cref="InvalidOperationException">A field contains the separator</exception>
    public string Format(char separator)
    {
        string[] fields =
        [
            Target,
            Input,
            Parameter,
            Delay.ToString(CultureInfo.InvariantCulture),
            TimesToFire.ToString(CultureInfo.InvariantCulture),
        ];

        if (fields.Any(field => field.Contains(separator, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"Output {Name} on line {Line} can't be written with '{separator}' separators, a field contains one"
            );
        }

        return string.Join(separator, fields);
    }
}

/// <summary>One convex piece of a brush entity.</summary>
public sealed class ExportSolid
{
    public const string OriginMaterial = "TOOLS/TOOLSORIGIN";

    /// <summary>Hammer id, if given.</summary>
    public int? Id { get; init; }

    public List<ExportSide> Sides { get; } = [];

    /// <summary>Brush contents from a <c>"contents"</c> override, replacing the ones derived from materials.</summary>
    public int? Contents { get; init; }

    public int Line { get; init; }

    /// <summary>
    /// An origin brush only marks the entity origin and isn't written: every side uses <see cref="OriginMaterial"/>.
    /// </summary>
    public bool IsOriginBrush =>
        Sides.Count > 0 && Sides.All(side => side.Material.Equals(OriginMaterial, StringComparison.OrdinalIgnoreCase));

    /// <summary>A name for messages, e.g. "solid 397 (line 7230)".</summary>
    public string Describe()
    {
        return Id is { } id ? $"solid {id} (line {Line})" : $"solid at line {Line}";
    }
}

public sealed class ExportSide
{
    /// <summary>Hammer id, if given.</summary>
    public int? Id { get; init; }

    /// <summary>The three points of the VMF <c>plane</c> key, in file order.</summary>
    public required Vec3d[] Points { get; init; }

    public required string Material { get; init; }

    /// <summary>Texture U axis, if given.</summary>
    public TextureAxis? UAxis { get; init; }

    /// <summary>Texture V axis, if given.</summary>
    public TextureAxis? VAxis { get; init; }

    /// <summary>Lightmap luxels per world unit (16 if not given).</summary>
    public int LightmapScale { get; init; } = 16;

    /// <summary><c>"trigger"</c> override for the trigger surface flag, null if not given.</summary>
    public bool? Trigger { get; init; }

    /// <summary><c>"nodraw"</c> override for the nodraw surface flag, null if not given.</summary>
    public bool? Nodraw { get; init; }

    /// <summary><c>"translucent"</c> override, null if not given.</summary>
    public bool? Translucent { get; init; }

    public int Line { get; init; }
}

/// <summary>A VMF texture axis, <c>"[x y z shift] scale"</c>.</summary>
public readonly record struct TextureAxis(Vec3d Axis, double Shift, double Scale);
