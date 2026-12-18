namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.BrushEntities.Vmf;

[TestFixture]
public class BrushEntityExportParserTests
{
    // Sides per solid of each test case, counted from tm_test.vmf
    private static readonly (string Name, int[] Sides)[] TestCases =
    [
        ("tm_01_box_basic", [6]),
        ("tm_02_box_offset", [6]),
        ("tm_03_box_halfcentre", [6]),
        ("tm_04_box_thin", [6]),
        ("tm_05_box_sliver", [6]),
        ("tm_06_rot_yaw", [6]),
        ("tm_07_rot_all", [6]),
        ("tm_08_wedge", [5]),
        ("tm_09_prism_tri", [5]),
        ("tm_10_cylinder16", [18]),
        ("tm_11_pyramid", [5]),
        ("tm_12_multi_touching", [6, 6, 6]),
        ("tm_13_multi_touching_poly", [6, 6, 6]),
        ("tm_14_multi_overlap", [6, 6]),
        ("tm_15_multi_disjoint", [6, 6]),
        ("tm_16_in_wall", [6]),
        ("tm_17_nodraw", [6]),
        ("tm_18_nodraw_mixed", [6]),
        ("tm_19_visible_lit", [6]),
        ("tm_20_visible_aligned", [6]),
        ("tm_21_translucent", [6]),
        ("tm_22_origin_brush", [6, 6]),
        ("tm_23_teleport_outputs", [6]),
        ("tm_24_push_flags", [6]),
        ("tm_25_custom_class", [6]),
        ("tm_26_far", [6]),
        ("tm_26b_far_v25", [6]),
        ("tm_27_big", [6]),
    ];

    private static readonly string[] OutputNames = ["OnStartTouch", "OnEndTouch", "OnStartTouch"];

    private static readonly string[] HiddenClassNames = ["trigger_once", "trigger_multiple"];

    private const string Box = """
        solid
        {
            "id" "2"
            side { "id" "3" "plane" "(0 0 64) (0 64 64) (64 64 64)" "material" "TOOLS/TOOLSTRIGGER" }
            side { "id" "4" "plane" "(0 64 0) (0 0 0) (64 0 0)" "material" "TOOLS/TOOLSTRIGGER" }
            side { "id" "5" "plane" "(0 0 0) (0 64 0) (0 64 64)" "material" "TOOLS/TOOLSTRIGGER" }
            side { "id" "6" "plane" "(64 64 0) (64 0 0) (64 0 64)" "material" "TOOLS/TOOLSTRIGGER" }
            side { "id" "7" "plane" "(64 0 0) (0 0 0) (0 0 64)" "material" "TOOLS/TOOLSTRIGGER" }
            side { "id" "8" "plane" "(0 64 0) (64 64 0) (64 64 64)" "material" "TOOLS/TOOLSTRIGGER" }
        }
        """;

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(Maps))]
    public void ParsesTestConfig(TriggerMakerMap map)
    {
        BrushEntityExport export = TriggerConfigs.For(map);
        (string Name, int[] Sides)[] expected =
        [
            .. TestCases.Where(c => map.BspVersion == 25 || !c.Name.StartsWith("tm_26b_", StringComparison.Ordinal)),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                export.Entities.Select(e => (e.Get("targetname"), e.Solids.Select(s => s.Sides.Count).ToArray())),
                Is.EqualTo(expected.Select(c => ((string?)c.Name, c.Sides)))
            );
            Assert.That(export.Entities.Select(e => e.TriggerMakerId).Distinct().Count(), Is.EqualTo(expected.Length));
            Assert.That(export.Entities, Has.All.Matches<ExportEntity>(e => e.TriggerMakerIdGenerated));
            Assert.That(export.Entities, Has.All.Matches<ExportEntity>(e => e.Origin is not null));
            Assert.That(
                export.Entities,
                Has.All.Matches<ExportEntity>(e => e.Get("id") is null && e.Get("origin") is null)
            );
            Assert.That(export.Entities, Has.All.Matches<ExportEntity>(e => e.Get("solid") == "6"));
        }
    }

    [Test]
    public void ParsesTestConfigDetails()
    {
        var entities = TriggerConfigs
            .For(TestAssets.TriggerMakerMaps[2])
            .Entities.ToDictionary(e => e.Get("targetname")!);

        ExportEntity origin = entities["tm_22_origin_brush"];
        ExportEntity teleport = entities["tm_23_teleport_outputs"];
        List<ExportSide> aligned = entities["tm_20_visible_aligned"].Solids[0].Sides;
        IEnumerable<ExportSide> AllSides(string name) => entities[name].Solids.SelectMany(s => s.Sides);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entities["tm_01_box_basic"].ClassName, Is.EqualTo("trigger_multiple"));
            Assert.That(entities["tm_01_box_basic"].Origin, Is.EqualTo(new Vec3d(-256, -1280, 192)));

            Assert.That(origin.Origin, Is.EqualTo(new Vec3d(-1744, 288, 88)));
            Assert.That((origin.Solids[0].IsOriginBrush, origin.Solids[1].IsOriginBrush), Is.EqualTo((false, true)));
            Assert.That(origin.Solids[0].Id, Is.EqualTo(397));
            Assert.That(origin.Solids[0].Sides[0].Id, Is.EqualTo(398));
            Assert.That(
                origin.Solids[0].Sides[0].Points,
                Is.EqualTo(new[] { new Vec3d(-1856, 192, 192), new Vec3d(-1856, 320, 192), new Vec3d(-1728, 320, 192) })
            );

            Assert.That(teleport.ClassName, Is.EqualTo("trigger_teleport"));
            Assert.That(teleport.Get("target"), Is.EqualTo("tm_dest"));
            Assert.That(
                teleport.Outputs,
                Is.EqualTo(
                    new[]
                    {
                        new ExportOutput(
                            "OnStartTouch",
                            "existing_trigger",
                            "Disable",
                            "",
                            0.5f,
                            -1,
                            ExportOutput.Esc,
                            7492
                        ),
                        new ExportOutput(
                            "OnEndTouch",
                            "!activator",
                            "AddOutput",
                            "gravity 0.5",
                            0,
                            1,
                            ExportOutput.Esc,
                            7493
                        ),
                        new ExportOutput(
                            "OnStartTouch",
                            "existing_trigger",
                            "Enable",
                            "",
                            2,
                            -1,
                            ExportOutput.Esc,
                            7494
                        ),
                    }
                )
            );

            Assert.That(entities["tm_24_push_flags"].ClassName, Is.EqualTo("trigger_push"));
            Assert.That(entities["tm_25_custom_class"].Get("tm_custom"), Is.EqualTo("hello world"));

            Assert.That(aligned[0].UAxis, Is.EqualTo(new TextureAxis(new Vec3d(1, 0, 0), 0, 0.5)));
            Assert.That(aligned[2].LightmapScale, Is.EqualTo(32));
            Assert.That(aligned[3].UAxis, Is.EqualTo(new TextureAxis(new Vec3d(0, 0.707107, -0.707107), 0, 0.25)));
            Assert.That(aligned[4].VAxis, Is.EqualTo(new TextureAxis(new Vec3d(0, 0, -1), -19, 0.25)));
            Assert.That(aligned.Select(s => s.Material).Distinct().Single(), Is.EqualTo("DEV/DEV_MEASUREGENERIC01"));

            Assert.That(
                AllSides("tm_17_nodraw").Select(s => s.Material).Distinct().Single(),
                Is.EqualTo("TOOLS/TOOLSNODRAW")
            );
            Assert.That(AllSides("tm_18_nodraw_mixed").Count(s => s.Material == "TOOLS/TOOLSTRIGGER"), Is.EqualTo(1));
            Assert.That(AllSides("tm_21_translucent").Select(s => s.Translucent), Has.All.True);
            Assert.That(AllSides("tm_01_box_basic").Select(s => s.Translucent), Has.All.Null);
        }
    }

    [Test]
    public void SkipsPointEntitiesInTestVmf()
    {
        using FileStream stream = File.OpenRead(TestAssets.TriggerMakerVmf);
        BrushEntityExport export = BrushEntityExportParser.Parse(stream);

        using (Assert.EnterMultipleScope())
        {
            // 42 entities, 11 of them point entities (lights, props, the teleport destination, ...)
            Assert.That(export.Entities, Has.Count.EqualTo(31));
            Assert.That(
                export.Warnings.Count(w => w.Message.EndsWith("has no solids, skipped", StringComparison.Ordinal)),
                Is.EqualTo(11)
            );
            Assert.That(
                export.Warnings,
                Has.Member(
                    new ExportWarning(2810, "info_teleport_destination 'tm_dest' (line 2810) has no solids, skipped")
                )
            );
        }
    }

    [Test]
    public void ReadsOverrides()
    {
        BrushEntityExport export = BrushEntityExportParser.Parse(
            """
            entity
            {
                "classname" "trigger_multiple"
                solid
                {
                    "contents" "0x10000002"
                    side { "plane" "(0 0 64) (0 64 64) (64 64 64)" "material" "a" "trigger" "1" "nodraw" "0" "translucent" "1" }
                    side { "plane" "(0 64 0) (0 0 0) (64 0 0)" "material" "a" }
                    side { "plane" "(0 0 0) (0 64 0) (0 64 64)" "material" "a" }
                    side { "plane" "(64 64 0) (64 0 0) (64 0 64)" "material" "a" }
                }
                solid
                {
                    "contents" "1"
                    side { "plane" "(0 0 64) (0 64 64) (64 64 64)" "material" "a" }
                    side { "plane" "(0 64 0) (0 0 0) (64 0 0)" "material" "a" }
                    side { "plane" "(0 0 0) (0 64 0) (0 64 64)" "material" "a" }
                    side { "plane" "(64 64 0) (64 0 0) (64 0 64)" "material" "a" }
                }
            }
            """
        );

        List<ExportSolid> solids = export.Entities.Single().Solids;
        ExportSide side = solids[0].Sides[0];
        ExportSide plain = solids[0].Sides[1];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(solids.Select(s => s.Contents), Is.EqualTo(new int?[] { 0x10000002, 1 }));
            Assert.That(
                (side.Trigger, side.Nodraw, side.Translucent),
                Is.EqualTo(((bool?)true, (bool?)false, (bool?)true))
            );
            Assert.That(
                (plain.Trigger, plain.Nodraw, plain.Translucent),
                Is.EqualTo(((bool?)null, (bool?)null, (bool?)null))
            );
            Assert.That(
                (plain.UAxis, plain.VAxis, plain.LightmapScale, plain.Id),
                Is.EqualTo(((TextureAxis?)null, (TextureAxis?)null, 16, (int?)null))
            );
        }
    }

    [Test]
    public void ReadsCommaAndEscOutputs()
    {
        ExportEntity entity = ParseEntity(
            """
            connections
            {
                "OnStartTouch" "relay,Trigger,,0,-1"
                "OnEndTouch" "!activator<ESC>AddOutput<ESC>basevelocity 0,0,100<ESC>0.25<ESC>1"
                "OnStartTouch" "relay,Kill,,1.5,1"
            }
            """.Replace("<ESC>", "\u001b", StringComparison.Ordinal)
        );

        List<ExportOutput> outputs = entity.Outputs;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outputs.Select(o => o.Name), Is.EqualTo(OutputNames));
            Assert.That(
                outputs[0],
                Is.EqualTo(new ExportOutput("OnStartTouch", "relay", "Trigger", "", 0, -1, ',', 7))
            );
            Assert.That(outputs[1].Parameter, Is.EqualTo("basevelocity 0,0,100"));
            Assert.That(outputs[1].Separator, Is.EqualTo(ExportOutput.Esc));
            Assert.That(outputs[0].Format(ExportOutput.Esc), Is.EqualTo("relay\u001bTrigger\u001b\u001b0\u001b-1"));
            Assert.That(outputs[2].Format(','), Is.EqualTo("relay,Kill,,1.5,1"));
            Assert.That(
                outputs[1].Format(ExportOutput.Esc),
                Is.EqualTo("!activator\u001bAddOutput\u001bbasevelocity 0,0,100\u001b0.25\u001b1")
            );
            Assert.That(() => outputs[1].Format(','), Throws.InvalidOperationException);
        }
    }

    [Test]
    public void KeepsDuplicateKeysAndDropsWriterKeys()
    {
        BrushEntityExport export = BrushEntityExportParser.Parse(
            $$"""
            entity
            {
                "id" "1"
                "classname" "trigger_multiple"
                "origin" "1 2.5 -3"
                "model" "*5"
                "hammerid" "77"
                "_trigger_maker" " a1b2c3d4 "
                "spawnflags" "1"
                "custom" "a"
                "custom" "b"
                {{Box}}
            }
            """
        );

        ExportEntity entity = export.Entities.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                entity.KeyValues.Select(kv => (kv.Key, kv.Value)),
                Is.EqualTo(
                    new[] { ("classname", "trigger_multiple"), ("spawnflags", "1"), ("custom", "a"), ("custom", "b") }
                )
            );
            Assert.That(entity.Origin, Is.EqualTo(new Vec3d(1, 2.5, -3)));
            Assert.That(entity.TriggerMakerId, Is.EqualTo("a1b2c3d4"));
            Assert.That(entity.TriggerMakerIdGenerated, Is.False);
            Assert.That(
                export.Warnings,
                Is.EqualTo(
                    new[]
                    {
                        new ExportWarning(6, "Ignored 'model' on trigger_multiple (line 1)"),
                        new ExportWarning(7, "Ignored 'hammerid' on trigger_multiple (line 1)"),
                    }
                )
            );
        }
    }

    [Test]
    public void GeneratesMissingTriggerMakerIds()
    {
        BrushEntityExport export = BrushEntityExportParser.Parse(
            $$"""
            entity { "classname" "trigger_multiple" "targetname" "a" {{Box}} }
            entity { "classname" "trigger_multiple" "_trigger_maker" "" {{Box}} }
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(export.Entities.Select(e => e.TriggerMakerId), Has.All.Match("^[0-9a-f]{8}$"));
            Assert.That(export.Entities[0].TriggerMakerId, Is.Not.EqualTo(export.Entities[1].TriggerMakerId));
            Assert.That(export.Entities, Has.All.Matches<ExportEntity>(e => e.TriggerMakerIdGenerated));
            Assert.That(
                export.Warnings[0].ToString(),
                Is.EqualTo(
                    $"Line 1: trigger_multiple 'a' (line 1) has no _trigger_maker key, generated id {export.Entities[0].TriggerMakerId}"
                )
            );
        }
    }

    [Test]
    public void SkipsPointEntities()
    {
        BrushEntityExport export = BrushEntityExportParser.Parse(
            $$"""
            world { "classname" "worldspawn" {{Box}} }
            entity
            {
                "classname" "info_target"
                "targetname" "dest"
            }
            entity { "classname" "trigger_multiple" "_trigger_maker" "1" {{Box}} }
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(export.Entities.Single().ClassName, Is.EqualTo("trigger_multiple"));
            Assert.That(
                export.Warnings,
                Is.EqualTo(new[] { new ExportWarning(11, "info_target 'dest' (line 11) has no solids, skipped") })
            );
        }
    }

    [Test]
    public void ReadsHiddenEntitiesAndSolids()
    {
        BrushEntityExport export = BrushEntityExportParser.Parse(
            $$"""
            hidden
            {
                entity { "classname" "trigger_once" "_trigger_maker" "1" {{Box}} }
            }
            entity
            {
                "classname" "trigger_multiple"
                "_trigger_maker" "2"
                {{Box}}
                hidden { {{Box}} }
                editor { "color" "220 30 220" }
            }
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(export.Entities.Select(e => e.ClassName), Is.EqualTo(HiddenClassNames));
            Assert.That(export.Entities[1].Solids, Has.Count.EqualTo(2));
        }
    }

    [TestCase("\"classname\" \"\"", 1, "Entity has no classname")]
    [TestCase("\"classname\" \"worldspawn\"", 1, "worldspawn must be a world block, not an entity")]
    [TestCase("\"classname\" \"t\" \"origin\" \"1 2\"", 1, "Invalid origin '1 2', expected three numbers")]
    [TestCase("\"classname\" \"t\" \"origin\" \"1 2 NaN\"", 1, "Invalid origin '1 2 NaN', expected three numbers")]
    [TestCase(
        "\"classname\" \"t\" connections { \"OnTrigger\" \"a,b,c,0\" }",
        1,
        "Output OnTrigger has 4 fields, expected 5 (target, input, parameter, delay, times to fire)"
    )]
    [TestCase(
        "\"classname\" \"t\" connections { \"OnTrigger\" \"a,b,c,soon,1\" }",
        1,
        "Output OnTrigger has an invalid delay 'soon'"
    )]
    [TestCase(
        "\"classname\" \"t\" connections { \"OnTrigger\" \"a,b,c,0,once\" }",
        1,
        "Output OnTrigger has an invalid times to fire 'once'"
    )]
    public void ReportsEntityErrors(string body, int line, string message)
    {
        AssertError($"entity {{ {body} }}", line, message);
    }

    [TestCase("\"contents\" \"solid\"", "Invalid contents 'solid', expected a decimal or 0x hex number")]
    [TestCase("\"id\" \"x\"", "Invalid solid id 'x'")]
    public void ReportsSolidErrors(string key, string message)
    {
        AssertError($"entity {{ \"classname\" \"t\" solid {{ {key} {Sides(4)} }} }}", 1, message);
    }

    [Test]
    public void ReportsTooFewSides()
    {
        AssertError(
            $"entity {{ \"classname\" \"t\"\nsolid {{ \"id\" \"9\" {Sides(3)} }} }}",
            2,
            "solid 9 (line 2) has 3 sides, a convex solid needs at least 4"
        );
    }

    [TestCase("\"material\" \"a\"", "Side has no plane")]
    [TestCase("\"plane\" \"(0 0 0) (0 1 0) (1 1 0)\"", "Side has no material")]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0)\" \"material\" \"a\"",
        "Invalid plane '(0 0 0) (0 1 0)', expected three points like (x y z) (x y z) (x y z)"
    )]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0) (1 1)\" \"material\" \"a\"",
        "Invalid plane point '1 1', expected three numbers"
    )]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0) (1 1 0)\" \"material\" \"a\" \"uaxis\" \"[1 0 0] 0.25\"",
        "Invalid uaxis '[1 0 0] 0.25', expected [x y z shift] scale"
    )]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0) (1 1 0)\" \"material\" \"a\" \"vaxis\" \"[0 1 0 0] 0\"",
        "Invalid vaxis '[0 1 0 0] 0', the scale can't be 0"
    )]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0) (1 1 0)\" \"material\" \"a\" \"nodraw\" \"yes\"",
        "Invalid nodraw 'yes', expected 0 or 1"
    )]
    [TestCase(
        "\"plane\" \"(0 0 0) (0 1 0) (1 1 0)\" \"material\" \"a\" \"lightmapscale\" \"0\"",
        "Invalid lightmapscale '0', expected a positive integer"
    )]
    public void ReportsSideErrors(string side, string message)
    {
        AssertError($"entity {{ \"classname\" \"t\" solid {{ side {{ {side} }} {Sides(3)} }} }}", 1, message);
    }

    [Test]
    public void ReportsVmfErrors()
    {
        BrushEntityExportException ex = Assert.Throws<BrushEntityExportException>(
            () => BrushEntityExportParser.Parse("entity\n{\n\"classname\"\n}")
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ex.Line, Is.EqualTo(4));
            Assert.That(ex.Message, Is.EqualTo("Line 4: Expected a quoted value or '{' after 'classname', got '}'"));
            Assert.That(ex.InnerException, Is.InstanceOf<VmfParseException>());
        }
    }

    private static string Sides(int count)
    {
        return string.Concat(
            Enumerable.Repeat("side { \"plane\" \"(0 0 0) (0 1 0) (1 1 0)\" \"material\" \"a\" } ", count)
        );
    }

    private static ExportEntity ParseEntity(string body)
    {
        return BrushEntityExportParser
            .Parse($"entity\n{{\n\"classname\" \"trigger_multiple\"\n\"_trigger_maker\" \"1\"\n{body}\n{Box}\n}}")
            .Entities.Single();
    }

    private static void AssertError(string text, int line, string message)
    {
        BrushEntityExportException ex = Assert.Throws<BrushEntityExportException>(
            () => BrushEntityExportParser.Parse(text)
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ex.Line, Is.EqualTo(line));
            Assert.That(ex.Message, Is.EqualTo($"Line {line}: {message}"));
        }
    }
}
