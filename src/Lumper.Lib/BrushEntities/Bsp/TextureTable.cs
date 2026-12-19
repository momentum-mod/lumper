namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// A map's texdata and texinfo for adding brush entities. Materials and texture mappings the map already has are
/// reused; new ones are kept here, numbered after the map's, until <see cref="AppendTo"/> adds them. Nothing touches
/// the map before that.
///
/// Surface flags come from the material, which vbsp reads from the game's material files. Lumper usually can't, so
/// per side they come from, in order: the export's own <c>trigger</c>/<c>nodraw</c>/<c>translucent</c> keys, the
/// flags the map already uses with the material, a table of well-known tool materials, or none. Faces are never
/// lit, so <see cref="SurfaceFlag.Nolight"/> is always added.
/// </summary>
public sealed partial class TextureTable
{
    public const int ContentsSolid = 0x1;
    public const int ContentsWindow = 0x2;
    public const int ContentsTranslucent = 0x10000000;

    /// <summary>Reflectivity for new texdata, since the material's colour isn't known.</summary>
    public const float DefaultReflectivity = 0.5f;

    // Hammer's default texture scale, for sides the export gives no texture axes
    private const double DefaultTextureScale = 0.25;

    private static readonly Dictionary<string, SurfaceFlag> ToolMaterials = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tools/toolstrigger"] = SurfaceFlag.Trigger | SurfaceFlag.Nolight,
        ["tools/toolsnodraw"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolsclip"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolsplayerclip"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolsnpcclip"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolsinvisible"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolsorigin"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight,
        ["tools/toolshint"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight | SurfaceFlag.Hint,
        ["tools/toolsskip"] = SurfaceFlag.Nodraw | SurfaceFlag.Nolight | SurfaceFlag.Skip,
        ["tools/toolsskybox"] = SurfaceFlag.Sky | SurfaceFlag.Nolight,
        ["tools/toolsskybox2d"] = SurfaceFlag.Sky | SurfaceFlag.Sky2d | SurfaceFlag.Nolight,
    };

    // The axis a texture is projected along, then its u and v axes, for floor, ceiling and the four walls
    private static readonly (Vec3d Normal, Vec3d U, Vec3d V)[] BaseAxes =
    [
        (new(0, 0, 1), new(1, 0, 0), new(0, -1, 0)),
        (new(0, 0, -1), new(1, 0, 0), new(0, -1, 0)),
        (new(1, 0, 0), new(0, 1, 0), new(0, 0, -1)),
        (new(-1, 0, 0), new(0, 1, 0), new(0, 0, -1)),
        (new(0, 1, 0), new(1, 0, 0), new(0, 0, -1)),
        (new(0, -1, 0), new(1, 0, 0), new(0, 0, -1)),
    ];

    private readonly List<TexInfo> _texInfos;
    private readonly List<TexData> _texData;
    private readonly PakfileLump? _pakfile;
    private readonly int _maxTexInfo;
    private readonly int _maxTexData;

    private readonly List<TexInfo> _newTexInfos = [];
    private readonly List<TexData> _newTexData = [];

    // Texdata index by material name; texinfo indices by texdata index; flags the map uses with each material
    private readonly Dictionary<string, int> _texDataByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, List<int>> _texInfosByTexData = [];
    private readonly Dictionary<string, SurfaceFlag> _mapFlags = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="bsp">The map; it isn't changed until <see cref="AppendTo"/></param>
    /// <param name="limits">The map format's limits</param>
    /// <exception cref="InvalidOperationException">The map has no texinfo or texdata lump</exception>
    public TextureTable(BspFile bsp, BspLimits limits)
    {
        _texInfos =
            bsp.GetLump<TexInfoLump>()?.Data ?? throw new InvalidOperationException("The map has no texinfo lump");
        _texData =
            bsp.GetLump<TexDataLump>()?.Data ?? throw new InvalidOperationException("The map has no texdata lump");
        _pakfile = bsp.GetLump<PakfileLump>();
        _maxTexInfo = limits.Texinfo;
        _maxTexData = limits.Texdata;
        FirstNewTexInfo = _texInfos.Count;
        FirstNewTexData = _texData.Count;

        for (int i = 0; i < _texData.Count; i++)
            _ = _texDataByName.TryAdd(_texData[i].TexName, i);

        for (int i = 0; i < _texInfos.Count; i++)
        {
            int texData = _texInfos[i].TexDataPointer;
            IndexTexInfo(texData, i);
            if (texData >= 0 && texData < _texData.Count)
                _ = _mapFlags.TryAdd(_texData[texData].TexName, _texInfos[i].Flags);
        }
    }

    /// <summary>Index of the first texinfo that isn't in the map yet.</summary>
    public int FirstNewTexInfo { get; }

    /// <summary>Index of the first texdata that isn't in the map yet.</summary>
    public int FirstNewTexData { get; }

    /// <summary>The texinfos to add, in order, numbered from <see cref="FirstNewTexInfo"/>.</summary>
    public IReadOnlyList<TexInfo> NewTexInfos => _newTexInfos;

    /// <summary>The texdata to add, in order, numbered from <see cref="FirstNewTexData"/>.</summary>
    public IReadOnlyList<TexData> NewTexData => _newTexData;

    /// <summary>The surface flags for a side.</summary>
    public SurfaceFlag FlagsFor(ExportSide side)
    {
        SurfaceFlag flags = _mapFlags.TryGetValue(side.Material, out SurfaceFlag mapFlags)
            ? mapFlags
            : ToolMaterials.GetValueOrDefault(side.Material);

        flags = Override(flags, side.Trigger, SurfaceFlag.Trigger);
        flags = Override(flags, side.Nodraw, SurfaceFlag.Nodraw);
        flags = Override(flags, side.Translucent, SurfaceFlag.Trans);

        // Lighting needs light data, which we never write
        return (flags | SurfaceFlag.Nolight) & ~SurfaceFlag.Bumplight;
    }

    /// <summary>
    /// A solid's contents: its own <c>contents</c> key if it has one, else window and translucent if any side is
    /// translucent, else solid.
    /// </summary>
    public int ContentsFor(ExportSolid solid)
    {
        if (solid.Contents is { } contents)
            return contents;

        return solid.Sides.Any(s => FlagsFor(s).HasFlag(SurfaceFlag.Trans))
            ? ContentsWindow | ContentsTranslucent
            : ContentsSolid;
    }

    /// <summary>
    /// The texinfo for a side, adding one (and the material's texdata) if the map has no identical one.
    /// </summary>
    /// <param name="side">The export side</param>
    /// <param name="worldPlane">
    /// The side's outward plane in world space; only used to align the texture when the side has no texture axes
    /// </param>
    /// <param name="origin">The entity's origin: texture shifts are stored relative to it</param>
    /// <exception cref="InvalidOperationException">The map would have more texinfo or texdata than allowed</exception>
    public int TexInfoFor(ExportSide side, PlaneD worldPlane, Vec3d origin)
    {
        int texData = TexDataFor(side.Material);
        TexInfo texInfo = Mapping(side, worldPlane, origin);
        texInfo.Flags = FlagsFor(side);
        texInfo.TexDataPointer = texData;
        texInfo.TexData = texData < FirstNewTexData ? _texData[texData] : _newTexData[texData - FirstNewTexData];

        if (_texInfosByTexData.TryGetValue(texData, out List<int>? candidates))
        {
            foreach (int i in candidates)
            {
                if (Same(i < FirstNewTexInfo ? _texInfos[i] : _newTexInfos[i - FirstNewTexInfo], texInfo))
                    return i;
            }
        }

        int index = FirstNewTexInfo + _newTexInfos.Count;
        if (index >= _maxTexInfo)
        {
            throw new InvalidOperationException(
                $"The map would have more than the {_maxTexInfo} texinfos its format allows"
            );
        }

        _newTexInfos.Add(texInfo);
        IndexTexInfo(texData, index);
        return index;
    }

    /// <summary>
    /// The texinfo for a brush side that makes no face, such as a nodraw or hidden side. Only collision uses its
    /// texinfo, so like vbsp this takes an identical texinfo if there is one, else the first with the same flags and
    /// material, and only adds one when neither exists. (vbsp accepts any material with the same surface properties,
    /// which aren't known here.)
    /// </summary>
    /// <remarks>Call it after every face's texinfo, as vbsp settles these sides last.</remarks>
    /// <inheritdoc cref="TexInfoFor"/>
    public int TexInfoForSideWithoutFace(ExportSide side, PlaneD worldPlane, Vec3d origin)
    {
        int texData = TexDataFor(side.Material);
        TexInfo texInfo = Mapping(side, worldPlane, origin);
        texInfo.Flags = FlagsFor(side);
        texInfo.TexDataPointer = texData;
        if (_texInfosByTexData.TryGetValue(texData, out List<int>? candidates))
        {
            int? sameFlags = null;
            foreach (int i in candidates)
            {
                TexInfo candidate = i < FirstNewTexInfo ? _texInfos[i] : _newTexInfos[i - FirstNewTexInfo];
                if (Same(candidate, texInfo))
                    return i;
                if (sameFlags is null && candidate.Flags == texInfo.Flags)
                    sameFlags = i;
            }

            if (sameFlags is { } index)
                return index;
        }

        return TexInfoFor(side, worldPlane, origin);
    }

    /// <summary>The texdata index for a material (case-insensitive), adding one if the map doesn't use it.</summary>
    /// <exception cref="InvalidOperationException">The map would have more texdata than its format allows</exception>
    public int TexDataFor(string material)
    {
        if (_texDataByName.TryGetValue(material, out int existing))
            return existing;

        int index = FirstNewTexData + _newTexData.Count;
        if (index >= _maxTexData)
        {
            throw new InvalidOperationException(
                $"The map would have more than the {_maxTexData} texdata its format allows"
            );
        }

        (int width, int height) = EmbeddedSize(material) ?? (1, 1);
        _newTexData.Add(
            new TexData
            {
                TexName = material,
                Reflectivity = [DefaultReflectivity, DefaultReflectivity, DefaultReflectivity],
                Width = width,
                Height = height,
                ViewWidth = width,
                ViewHeight = height,
            }
        );
        _texDataByName[material] = index;
        return index;
    }

    /// <summary>Add the new texdata and texinfos to the map's lumps.</summary>
    /// <remarks>The texdata string table is rebuilt from the texdata names when the map is saved.</remarks>
    public void AppendTo(BspFile bsp)
    {
        List<TexData> texData = bsp.GetLump<TexDataLump>()!.Data;
        List<TexInfo> texInfos = bsp.GetLump<TexInfoLump>()!.Data;
        if (texData.Count != FirstNewTexData || texInfos.Count != FirstNewTexInfo)
            throw new InvalidOperationException("The map's texdata or texinfo changed since the table was made");

        texData.AddRange(_newTexData);
        texInfos.AddRange(_newTexInfos);
    }

    private static SurfaceFlag Override(SurfaceFlag flags, bool? value, SurfaceFlag flag)
    {
        return value switch
        {
            true => flags | flag,
            false => flags & ~flag,
            null => flags,
        };
    }

    // The texture and lightmap vectors as vbsp computes them, in floats, so equal mappings compare equal
    internal static TexInfo Mapping(ExportSide side, PlaneD worldPlane, Vec3d origin)
    {
        (TextureAxis u, TextureAxis v) = side is { UAxis: { } ua, VAxis: { } va } ? (ua, va) : WorldAligned(worldPlane);
        TextureAxis[] axes = [u, v];
        float lightmapScale = side.LightmapScale;
        float[] o = [(float)origin.X, (float)origin.Y, (float)origin.Z];

        var texInfo = new TexInfo { TextureVectors = new float[2, 4], LightmapVectors = new float[2, 4] };
        for (int i = 0; i < 2; i++)
        {
            float scale = (float)axes[i].Scale;
            if (scale == 0)
                scale = 1;
            float[] axis = [(float)axes[i].Axis.X, (float)axes[i].Axis.Y, (float)axes[i].Axis.Z];
            float shift = (float)axes[i].Shift;

            for (int j = 0; j < 3; j++)
            {
                texInfo.TextureVectors[i, j] = axis[j] / scale;
                texInfo.LightmapVectors[i, j] = axis[j] / lightmapScale;
            }

            texInfo.TextureVectors[i, 3] = shift + Dot(o, texInfo.TextureVectors, i);
            texInfo.LightmapVectors[i, 3] = (scale / lightmapScale * shift) + Dot(o, texInfo.LightmapVectors, i);
        }

        return texInfo;
    }

    private static float Dot(float[] a, float[,] vectors, int row)
    {
        return (a[0] * vectors[row, 0]) + (a[1] * vectors[row, 1]) + (a[2] * vectors[row, 2]);
    }

    private static (TextureAxis U, TextureAxis V) WorldAligned(PlaneD plane)
    {
        // The first base axis closest to the normal; ties keep the earlier one
        int best = 0;
        double bestDot = 0;
        for (int i = 0; i < BaseAxes.Length; i++)
        {
            double dot = Vec3d.Dot(plane.Normal, BaseAxes[i].Normal);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = i;
            }
        }

        return (
            new TextureAxis(BaseAxes[best].U, 0, DefaultTextureScale),
            new TextureAxis(BaseAxes[best].V, 0, DefaultTextureScale)
        );
    }

    private static bool Same(TexInfo a, TexInfo b)
    {
        if (a.Flags != b.Flags || a.TexDataPointer != b.TexDataPointer)
            return false;

        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                // Bitwise, so -0 and 0 differ as they would for vbsp
                if (
                    BitConverter.SingleToInt32Bits(a.TextureVectors[i, j])
                        != BitConverter.SingleToInt32Bits(b.TextureVectors[i, j])
                    || BitConverter.SingleToInt32Bits(a.LightmapVectors[i, j])
                        != BitConverter.SingleToInt32Bits(b.LightmapVectors[i, j])
                )
                {
                    return false;
                }
            }
        }

        return true;
    }

    private void IndexTexInfo(int texData, int index)
    {
        if (!_texInfosByTexData.TryGetValue(texData, out List<int>? indices))
        {
            indices = [];
            _texInfosByTexData[texData] = indices;
        }

        indices.Add(index);
    }

    // The size of the material's base texture if the map embeds it
    private (int Width, int Height)? EmbeddedSize(string material)
    {
        if (_pakfile is null)
            return null;

        string texture = material;
        if (Find($"materials/{material}.vmt") is { } vmt)
        {
            Match match = BaseTexture().Match(Encoding.UTF8.GetString(vmt.GetData()));
            if (match.Success)
                texture = match.Groups[1].Value;
        }

        if (Find($"materials/{texture}.vtf") is not { } vtf)
            return null;

        // Header: signature, version (2 ints), header size, then width and height as shorts
        ReadOnlySpan<byte> data = vtf.GetData();
        if (data.Length < 20 || !data[..4].SequenceEqual("VTF\0"u8))
            return null;

        int width = BitConverter.ToUInt16(data[16..18]);
        int height = BitConverter.ToUInt16(data[18..20]);
        return width > 0 && height > 0 ? (width, height) : null;
    }

    private PakfileEntry? Find(string path)
    {
        string wanted = path.Replace('\\', '/');
        return _pakfile!.Entries.FirstOrDefault(e =>
            string.Equals(e.Key.Replace('\\', '/'), wanted, StringComparison.OrdinalIgnoreCase)
        );
    }

    [GeneratedRegex("""["]?\$basetexture["]?\s+["]?([^"\s]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex BaseTexture();
}
