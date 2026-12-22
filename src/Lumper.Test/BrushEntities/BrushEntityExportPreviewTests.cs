namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Export;

[TestFixture]
public class BrushEntityExportPreviewTests
{
    private const string TopSide = """side { "plane" "(-32 -32 64) (-32 32 64) (32 32 64)" "material" "a" }""";

    private const string OtherSides = """
        side { "plane" "(-32 32 0) (-32 -32 0) (32 -32 0)" "material" "a" }
        side { "plane" "(-32 -32 0) (-32 32 0) (-32 32 64)" "material" "a" }
        side { "plane" "(32 32 0) (32 -32 0) (32 -32 64)" "material" "a" }
        side { "plane" "(32 -32 0) (-32 -32 0) (-32 -32 64)" "material" "a" }
        side { "plane" "(-32 32 0) (32 32 0) (32 32 64)" "material" "a" }
        """;

    private const string Box = $$"""
        solid
        {
        {{TopSide}}
        {{OtherSides}}
        }
        """;

    [Test]
    public void ListsTheEntities()
    {
        var preview = BrushEntityExportPreview.FromText(
            $$"""
            entity { "classname" "trigger_push" "targetname" "a" "_trigger_maker" "1a2b3c4d" {{Box}} {{Box}} }
            entity { "classname" "trigger_once" {{Box}} }
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Is.Null);
            Assert.That(
                preview.Entities,
                Is.EqualTo(
                    new[]
                    {
                        new PreviewEntity("trigger_push", "a", 2, "1a2b3c4d"),
                        // Its id is generated, so it'll be a different one when it's added
                        new PreviewEntity("trigger_once", "", 1, ""),
                    }
                )
            );
        }
    }

    [Test]
    public void WarnsAboutSkippedEntities()
    {
        var preview = BrushEntityExportPreview.FromText("""entity { "classname" "info_target" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Is.Null);
            Assert.That(preview.Entities, Is.Empty);
            Assert.That(preview.Warnings.Single().Message, Does.Contain("has no solids, skipped"));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \n")]
    public void BlankTextIsValid(string? text)
    {
        var preview = BrushEntityExportPreview.FromText(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Is.Null);
            Assert.That(preview.Entities, Is.Empty);
        }
    }

    [Test]
    public void ReportsBadSyntaxWithItsLine()
    {
        var preview = BrushEntityExportPreview.FromText("entity\n{\n\"classname\"\n}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Does.StartWith("Line 4: "));
            Assert.That(preview.Entities, Is.Empty);
        }
    }

    [Test]
    public void ReportsBadGeometryWithItsLine()
    {
        var preview = BrushEntityExportPreview.FromText(
            $$"""
            entity { "classname" "trigger_once" {{Box}} }
            entity { "classname" "trigger_push"
            solid { {{OtherSides}} }
            }
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Does.Contain("trigger_push").And.Contain("line 11").And.Contain("isn't closed"));
            Assert.That(preview.Entities, Is.Empty, "the first entity is valid, but nothing would be added");
        }
    }

    [Test]
    public void AcceptsTheTestTriggers([Values(20, 25)] int bspVersion)
    {
        var preview = BrushEntityExportPreview.FromText(File.ReadAllText(TestAssets.TriggerMakerVmf));
        BrushEntityExport triggers = TriggerConfigs.For(bspVersion);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.Error, Is.Null);
            Assert.That(
                preview.Entities.Select(e => e.TargetName),
                Is.SupersetOf(triggers.Entities.Select(e => e.Get("targetname")))
            );
        }
    }
}
