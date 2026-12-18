namespace Lumper.Lib.BrushEntities.Export;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.BrushEntities.Vmf;

/// <summary>
/// Reads brush entities from a Trigger Maker export, or any VMF.
///
/// Takes every <c>entity</c> at the top level or inside a <c>hidden</c> block and ignores everything else (world,
/// visgroups, cameras, ...). Inside entities, solids may also sit in <c>hidden</c> blocks; unknown blocks and side
/// keys are ignored. Entities without solids are skipped with a warning.
///
/// Only the syntax is checked here. Whether the solids make valid convex brushes is checked when they're built.
/// </summary>
public static partial class BrushEntityExportParser
{
    /// <summary>Keys that aren't copied from the export because the writer sets them.</summary>
    private static readonly HashSet<string> WriterKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "origin",
        "model",
        "hammerid",
        ExportEntity.TriggerMakerIdKey,
    };

    /// <inheritdoc cref="Parse(VmfNode)"/>
    public static BrushEntityExport Parse(string text)
    {
        VmfNode root;
        try
        {
            root = VmfReader.Parse(text);
        }
        catch (VmfParseException ex)
        {
            throw new BrushEntityExportException(ex);
        }

        return Parse(root);
    }

    /// <inheritdoc cref="Parse(VmfNode)"/>
    public static BrushEntityExport Parse(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Read the brush entities of a parsed VMF.</summary>
    /// <exception cref="BrushEntityExportException">A value is missing or malformed</exception>
    public static BrushEntityExport Parse(VmfNode root)
    {
        var export = new BrushEntityExport();

        foreach (VmfNode node in WithHidden(root, "entity"))
        {
            ExportEntity entity = ParseEntity(node);
            if (entity.Solids.Count == 0)
            {
                export.Warnings.Add(new ExportWarning(node.Line, $"{entity.Describe()} has no solids, skipped"));
                continue;
            }

            if (entity.TriggerMakerIdGenerated)
            {
                export.Warnings.Add(
                    new ExportWarning(
                        node.Line,
                        $"{entity.Describe()} has no {ExportEntity.TriggerMakerIdKey} key, "
                            + $"generated id {entity.TriggerMakerId}"
                    )
                );
            }

            foreach (string key in new[] { "model", "hammerid" })
            {
                if (node.GetKeyValue(key) is { } kv)
                    export.Warnings.Add(new ExportWarning(kv.Line, $"Ignored '{kv.Key}' on {entity.Describe()}"));
            }

            export.Entities.Add(entity);
        }

        return export;
    }

    /// <summary>Generate a Trigger Maker id: 8 random hex digits.</summary>
    public static string GenerateTriggerMakerId()
    {
        return Guid.NewGuid().ToString("N")[..8];
    }

    // Child blocks with this name, directly or inside "hidden" blocks
    private static IEnumerable<VmfNode> WithHidden(VmfNode parent, string name)
    {
        foreach (VmfNode child in parent.Children)
        {
            if (child.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                yield return child;
            }
            else if (child.Name.Equals("hidden", StringComparison.OrdinalIgnoreCase))
            {
                foreach (VmfNode hidden in child.ChildrenNamed(name))
                    yield return hidden;
            }
        }
    }

    private static ExportEntity ParseEntity(VmfNode node)
    {
        string className = node.Get("classname")?.Trim() ?? "";
        if (className.Length == 0)
            throw new BrushEntityExportException(node.Line, "Entity has no classname");
        if (className.Equals("worldspawn", StringComparison.OrdinalIgnoreCase))
            throw new BrushEntityExportException(node.Line, "worldspawn must be a world block, not an entity");

        Vec3d? origin = null;
        if (node.GetKeyValue("origin") is { } originKv)
            origin = ParseVector(originKv.Value, originKv.Line, "origin");

        string? id = node.Get(ExportEntity.TriggerMakerIdKey)?.Trim();
        bool generated = string.IsNullOrEmpty(id);

        var entity = new ExportEntity
        {
            ClassName = className,
            Origin = origin,
            TriggerMakerId = generated ? GenerateTriggerMakerId() : id!,
            TriggerMakerIdGenerated = generated,
            Line = node.Line,
        };

        foreach (VmfKeyValue kv in node.KeyValues)
        {
            if (!kv.Key.Equals("id", StringComparison.OrdinalIgnoreCase) && !WriterKeys.Contains(kv.Key))
                entity.KeyValues.Add(new KeyValuePair<string, string>(kv.Key, kv.Value));
        }

        foreach (VmfNode connections in node.ChildrenNamed("connections"))
        {
            foreach (VmfKeyValue kv in connections.KeyValues)
                entity.Outputs.Add(ParseOutput(kv));
        }

        foreach (VmfNode solid in WithHidden(node, "solid"))
            entity.Solids.Add(ParseSolid(solid));

        return entity;
    }

    private static ExportOutput ParseOutput(VmfKeyValue kv)
    {
        char separator = kv.Value.Contains(ExportOutput.Esc, StringComparison.Ordinal) ? ExportOutput.Esc : ',';
        string[] fields = kv.Value.Split(separator);
        if (fields.Length != 5)
        {
            throw new BrushEntityExportException(
                kv.Line,
                $"Output {kv.Key} has {fields.Length} fields, expected 5 (target, input, parameter, delay, times to fire)"
            );
        }

        if (
            !float.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float delay)
            || !float.IsFinite(delay)
        )
            throw new BrushEntityExportException(kv.Line, $"Output {kv.Key} has an invalid delay '{fields[3]}'");
        if (!int.TryParse(fields[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int times))
            throw new BrushEntityExportException(
                kv.Line,
                $"Output {kv.Key} has an invalid times to fire '{fields[4]}'"
            );

        return new ExportOutput(kv.Key, fields[0], fields[1], fields[2], delay, times, separator, kv.Line);
    }

    private static ExportSolid ParseSolid(VmfNode node)
    {
        int? contents = null;
        if (node.GetKeyValue("contents") is { } contentsKv)
            contents = ParseContents(contentsKv);

        var solid = new ExportSolid
        {
            Id = ParseId(node),
            Contents = contents,
            Line = node.Line,
        };

        foreach (VmfNode side in node.ChildrenNamed("side"))
            solid.Sides.Add(ParseSide(side));

        if (solid.Sides.Count < 4)
        {
            throw new BrushEntityExportException(
                node.Line,
                $"{solid.Describe()} has {solid.Sides.Count} sides, a convex solid needs at least 4"
            );
        }

        return solid;
    }

    private static ExportSide ParseSide(VmfNode node)
    {
        VmfKeyValue plane =
            node.GetKeyValue("plane") ?? throw new BrushEntityExportException(node.Line, "Side has no plane");

        string material = node.Get("material")?.Trim() ?? "";
        if (material.Length == 0)
            throw new BrushEntityExportException(node.Line, "Side has no material");

        int lightmapScale = 16;
        if (node.GetKeyValue("lightmapscale") is { } lightmapKv)
        {
            if (
                !int.TryParse(lightmapKv.Value, NumberStyles.None, CultureInfo.InvariantCulture, out lightmapScale)
                || lightmapScale < 1
            )
            {
                throw new BrushEntityExportException(
                    lightmapKv.Line,
                    $"Invalid lightmapscale '{lightmapKv.Value}', expected a positive integer"
                );
            }
        }

        return new ExportSide
        {
            Id = ParseId(node),
            Points = ParsePlane(plane),
            Material = material,
            UAxis = ParseAxis(node, "uaxis"),
            VAxis = ParseAxis(node, "vaxis"),
            LightmapScale = lightmapScale,
            Trigger = ParseFlag(node, "trigger"),
            Nodraw = ParseFlag(node, "nodraw"),
            Translucent = ParseFlag(node, "translucent"),
            Line = node.Line,
        };
    }

    private static int? ParseId(VmfNode node)
    {
        if (node.GetKeyValue("id") is not { } kv)
            return null;

        if (!int.TryParse(kv.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
            throw new BrushEntityExportException(kv.Line, $"Invalid {node.Name} id '{kv.Value}'");

        return id;
    }

    private static Vec3d[] ParsePlane(VmfKeyValue kv)
    {
        Match match = PlaneRegex().Match(kv.Value);
        if (!match.Success)
        {
            throw new BrushEntityExportException(
                kv.Line,
                $"Invalid plane '{kv.Value}', expected three points like (x y z) (x y z) (x y z)"
            );
        }

        return [.. Enumerable.Range(1, 3).Select(i => ParseVector(match.Groups[i].Value, kv.Line, "plane point"))];
    }

    private static TextureAxis? ParseAxis(VmfNode node, string key)
    {
        if (node.GetKeyValue(key) is not { } kv)
            return null;

        Match match = AxisRegex().Match(kv.Value);
        string[] parts = match.Success ? Split(match.Groups[1].Value) : [];
        if (
            parts.Length != 4
            || !TryParseDouble(parts[0], out double x)
            || !TryParseDouble(parts[1], out double y)
            || !TryParseDouble(parts[2], out double z)
            || !TryParseDouble(parts[3], out double shift)
            || !TryParseDouble(match.Groups[2].Value, out double scale)
        )
        {
            throw new BrushEntityExportException(kv.Line, $"Invalid {key} '{kv.Value}', expected [x y z shift] scale");
        }

        if (scale == 0)
            throw new BrushEntityExportException(kv.Line, $"Invalid {key} '{kv.Value}', the scale can't be 0");

        return new TextureAxis(new Vec3d(x, y, z), shift, scale);
    }

    private static bool? ParseFlag(VmfNode node, string key)
    {
        if (node.GetKeyValue(key) is not { } kv)
            return null;

        return kv.Value.Trim() switch
        {
            "1" => true,
            "0" => false,
            _ => throw new BrushEntityExportException(kv.Line, $"Invalid {key} '{kv.Value}', expected 0 or 1"),
        };
    }

    private static int ParseContents(VmfKeyValue kv)
    {
        string value = kv.Value.Trim();
        bool ok = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(value[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint contents)
            : uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out contents);

        if (!ok)
        {
            throw new BrushEntityExportException(
                kv.Line,
                $"Invalid contents '{kv.Value}', expected a decimal or 0x hex number"
            );
        }

        return unchecked((int)contents);
    }

    private static Vec3d ParseVector(string value, int line, string what)
    {
        string[] parts = Split(value);
        if (
            parts.Length != 3
            || !TryParseDouble(parts[0], out double x)
            || !TryParseDouble(parts[1], out double y)
            || !TryParseDouble(parts[2], out double z)
        )
        {
            throw new BrushEntityExportException(line, $"Invalid {what} '{value}', expected three numbers");
        }

        return new Vec3d(x, y, z);
    }

    private static string[] Split(string value)
    {
        return value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool TryParseDouble(string value, out double result)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
            && double.IsFinite(result);
    }

    [GeneratedRegex(@"^\s*\(([^()]*)\)\s*\(([^()]*)\)\s*\(([^()]*)\)\s*$")]
    private static partial Regex PlaneRegex();

    [GeneratedRegex(@"^\s*\[([^\[\]]*)\]\s*(\S+)\s*$")]
    private static partial Regex AxisRegex();
}

/// <summary>A Trigger Maker export that couldn't be read.</summary>
public sealed class BrushEntityExportException : Exception
{
    public BrushEntityExportException(int line, string message)
        : base($"Line {line}: {message}")
    {
        Line = line;
    }

    /// <summary>The export isn't valid VMF.</summary>
    public BrushEntityExportException(VmfParseException inner)
        : base(inner.Message, inner)
    {
        Line = inner.Line;
    }

    /// <summary>1-based line of the problem.</summary>
    public int Line { get; }
}
