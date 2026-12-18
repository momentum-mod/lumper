namespace Lumper.Lib.BrushEntities.Vmf;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>A keyvalue in a VMF block, with the line it's on.</summary>
public readonly record struct VmfKeyValue(string Key, string Value, int Line);

/// <summary>
/// A block in a VMF file: a name, its keyvalues and its child blocks, each in file order with duplicates kept.
///
/// Keys and block names are matched without case, as Hammer does.
/// </summary>
public sealed class VmfNode(string name, int line)
{
    /// <summary>Block name; empty for the root that holds the file's top-level blocks.</summary>
    public string Name { get; } = name;

    /// <summary>Line of the block name, 0 for the root.</summary>
    public int Line { get; } = line;

    public List<VmfKeyValue> KeyValues { get; } = [];

    public List<VmfNode> Children { get; } = [];

    /// <summary>Value of the first keyvalue with this key, or null.</summary>
    public string? Get(string key)
    {
        foreach (VmfKeyValue kv in KeyValues)
        {
            if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }

        return null;
    }

    /// <summary>First keyvalue with this key, or null.</summary>
    public VmfKeyValue? GetKeyValue(string key)
    {
        foreach (VmfKeyValue kv in KeyValues)
        {
            if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return kv;
        }

        return null;
    }

    /// <summary>Child blocks with this name, in file order.</summary>
    public IEnumerable<VmfNode> ChildrenNamed(string name)
    {
        return Children.Where(child => child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public override string ToString()
    {
        return $"{Name} (line {Line}, {KeyValues.Count} keyvalues, {Children.Count} blocks)";
    }
}
