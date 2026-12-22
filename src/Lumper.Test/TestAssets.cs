namespace Lumper.Test;

using Lumper.Lib.Bsp;

/// <summary>
/// Locates files in the repository's <c>devassets</c> folder and lists the BSPs tests can load.
/// </summary>
public static class TestAssets
{
    private static readonly Lazy<string> LazyRoot = new(FindDevassets);

    /// <summary>Absolute path of the <c>devassets</c> folder.</summary>
    public static string Root => LazyRoot.Value;

    /// <summary>Absolute path of a file or folder inside <c>devassets</c>.</summary>
    public static string Path(params string[] parts)
    {
        return System.IO.Path.Combine([Root, .. parts]);
    }

    /// <summary>The Trigger Maker export used to build the <c>_triggers</c> maps.</summary>
    public static string TriggerMakerVmf => Path("maps", "trigger_maker", "tm_test.vmf");

    /// <summary>
    /// Trigger Maker test maps, one per supported engine branch. <c>Without</c> has no <c>tm_*</c> triggers,
    /// <c>With</c> is the same map compiled by vbsp with them, used as the reference output.
    /// </summary>
    public static IReadOnlyList<TriggerMakerMap> TriggerMakerMaps { get; } =
        [
            new(
                "tf2",
                20,
                Path("maps", "trigger_maker", "tf2", "tm_test_tf2.bsp"),
                Path("maps", "trigger_maker", "tf2", "tm_test_tf2_triggers.bsp")
            ),
            new(
                "csgo",
                21,
                Path("maps", "trigger_maker", "csgo", "tm_test_csgo.bsp"),
                Path("maps", "trigger_maker", "csgo", "tm_test_csgo_triggers.bsp")
            ),
            new(
                "mom",
                25,
                Path("maps", "trigger_maker", "mom", "tm_test_mmod.bsp"),
                Path("maps", "trigger_maker", "mom", "tm_test_mmod_triggers.bsp")
            ),
        ];

    /// <summary>Every BSP in <c>devassets/maps</c>, as paths relative to <see cref="Root"/>.</summary>
    public static IEnumerable<string> AllMaps()
    {
        return Directory
            .EnumerateFiles(Path("maps"), "*.bsp", SearchOption.AllDirectories)
            .Select(p => System.IO.Path.GetRelativePath(Root, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
    }

    /// <summary>Load a BSP, failing the test if it doesn't load.</summary>
    public static BspFile LoadMap(string path)
    {
        string fullPath = System.IO.Path.IsPathRooted(path) ? path : Path(path);
        return BspFile.FromPath(fullPath, null) ?? throw new AssertionException($"Failed to load {fullPath}");
    }

    /// <summary>Environment variable with the path of a real, fully compressed map to test as well.</summary>
    public const string ExternalMapVariable = "LUMPER_TEST_EXTERNAL_MAP";

    /// <summary>
    /// Path of a map that isn't committed to devassets, from <see cref="ExternalMapVariable"/>. Marks the test as
    /// ignored if it isn't set or the file doesn't exist.
    /// </summary>
    public static string ExternalMap()
    {
        string? path = Environment.GetEnvironmentVariable(ExternalMapVariable);
        if (string.IsNullOrEmpty(path))
            Assert.Ignore($"Set {ExternalMapVariable} to a map's path to test it");
        if (!File.Exists(path))
            Assert.Ignore($"External map {path} not found");

        return path;
    }

    private static string FindDevassets()
    {
        for (DirectoryInfo? dir = new(TestContext.CurrentContext.TestDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = System.IO.Path.Combine(dir.FullName, "devassets");
            if (Directory.Exists(candidate))
                return candidate;
        }

        throw new DirectoryNotFoundException(
            $"Could not find a devassets folder above {TestContext.CurrentContext.TestDirectory}"
        );
    }
}

public sealed record TriggerMakerMap(string Game, int BspVersion, string Without, string With)
{
    public override string ToString()
    {
        return Game;
    }
}
