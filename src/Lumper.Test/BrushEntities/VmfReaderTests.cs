namespace Lumper.Test.BrushEntities;

using System.Text;
using Lumper.Lib.BrushEntities.Vmf;

[TestFixture]
public class VmfReaderTests
{
    private static readonly string[] SmallFileBlocks = ["versioninfo", "entity"];

    private static readonly string[] TriggerMakerVmfBlocks =
    [
        "versioninfo",
        "visgroups",
        "viewsettings",
        "world",
        "entity",
        "cameras",
        "cordons",
    ];

    [Test]
    public void ReadsBlocksAndKeyValues()
    {
        VmfNode root = VmfReader.Parse(
            """
            versioninfo
            {
                "formatversion" "100"
            }
            entity
            {
                "classname" "trigger_multiple"
                solid
                {
                    side { "plane" "(0 0 0) (0 128 0) (128 128 0)" }
                    side { "plane" "(0 0 64) (128 0 64) (128 128 64)" }
                }
            }
            """
        );

        VmfNode entity = root.ChildrenNamed("entity").Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.Name, Is.Empty);
            Assert.That(root.Children.Select(c => c.Name), Is.EqualTo(SmallFileBlocks));
            Assert.That(root.Children[0].Get("formatversion"), Is.EqualTo("100"));
            Assert.That(entity.Line, Is.EqualTo(5));
            Assert.That(entity.Get("classname"), Is.EqualTo("trigger_multiple"));
            Assert.That(entity.Children.Single().ChildrenNamed("side").Count(), Is.EqualTo(2));
            Assert.That(
                entity.Children.Single().Children[1].GetKeyValue("plane"),
                Is.EqualTo(new VmfKeyValue("plane", "(0 0 64) (128 0 64) (128 128 64)", 11))
            );
        }
    }

    [Test]
    public void KeyAndBlockCanShareAName()
    {
        VmfNode entity = VmfReader.Parse("entity { \"solid\" \"6\" solid { \"id\" \"2\" } }").Children.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entity.Get("solid"), Is.EqualTo("6"));
            Assert.That(entity.ChildrenNamed("solid").Single().Get("id"), Is.EqualTo("2"));
        }
    }

    [Test]
    public void KeepsDuplicateKeysInOrder()
    {
        VmfNode connections = VmfReader
            .Parse("connections { \"OnStartTouch\" \"a\" \"OnEndTouch\" \"b\" \"OnStartTouch\" \"c\" }")
            .Children.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                connections.KeyValues.Select(kv => (kv.Key, kv.Value)),
                Is.EqualTo(new[] { ("OnStartTouch", "a"), ("OnEndTouch", "b"), ("OnStartTouch", "c") })
            );
            Assert.That(connections.Get("OnStartTouch"), Is.EqualTo("a"));
        }
    }

    [Test]
    public void MatchesNamesWithoutCase()
    {
        VmfNode root = VmfReader.Parse("Entity { \"ClassName\" \"info_target\" }");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.ChildrenNamed("entity").Single().Get("classname"), Is.EqualTo("info_target"));
            Assert.That(root.Children.Single().Name, Is.EqualTo("Entity"));
            Assert.That(root.Children.Single().KeyValues.Single().Key, Is.EqualTo("ClassName"));
        }
    }

    [Test]
    public void AcceptsQuotedBlockNamesAndBareKeys()
    {
        VmfNode root = VmfReader.Parse("\"entity\" { classname \"info_target\" }");

        Assert.That(root.ChildrenNamed("entity").Single().Get("classname"), Is.EqualTo("info_target"));
    }

    [Test]
    public void CountsCrlfLines()
    {
        VmfNode root = VmfReader.Parse("a\r\n{\r\n\t\"k\" \"v\"\r\n}\r\nb\r\n{\r\n}\r\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.Children[0].KeyValues.Single(), Is.EqualTo(new VmfKeyValue("k", "v", 3)));
            Assert.That(root.Children[1].Line, Is.EqualTo(5));
        }
    }

    [Test]
    public void SkipsComments()
    {
        VmfNode root = VmfReader.Parse(
            """
            // Exported by the Trigger Maker
            entity // a trigger
            {
                "url" "http://example.com" // not a comment inside quotes
                // "hidden" "1"
            }
            """
        );

        VmfNode entity = root.Children.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entity.Line, Is.EqualTo(2));
            Assert.That(entity.KeyValues.Single(), Is.EqualTo(new VmfKeyValue("url", "http://example.com", 4)));
        }
    }

    [Test]
    public void KeepsStringContentAsIs()
    {
        VmfNode root = VmfReader.Parse(
            "c { \"OnStartTouch\" \"relay\u001bTrigger\u001b\u001b0\u001b-1\" \"k\" \"a\tb\\n\" }"
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.Children[0].Get("OnStartTouch"), Is.EqualTo("relay\u001bTrigger\u001b\u001b0\u001b-1"));
            Assert.That(root.Children[0].Get("k"), Is.EqualTo("a\tb\\n"));
        }
    }

    [Test]
    public void ReadsNestedBlocksAnyDepth()
    {
        // Deep enough to overflow the stack if blocks were parsed recursively
        const int depth = 100_000;
        var text = new StringBuilder();
        for (int i = 0; i < depth; i++)
            _ = text.Append("b{");
        _ = text.Append("\"k\" \"v\"");
        _ = text.Append('}', depth);

        VmfNode node = VmfReader.Parse(text.ToString());
        for (int i = 0; i < depth; i++)
            node = node.Children.Single();

        Assert.That(node.Get("k"), Is.EqualTo("v"));
    }

    [Test]
    public void ReadsEmptyText()
    {
        Assert.That(VmfReader.Parse(" \r\n// nothing\n").Children, Is.Empty);
    }

    [Test]
    public void SkipsByteOrderMark()
    {
        using var stream = new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. "a { \"k\" \"é\" }"u8]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(VmfReader.Parse(stream).Children.Single().Get("k"), Is.EqualTo("é"));
            Assert.That(VmfReader.Parse("﻿a { }").Children.Single().Name, Is.EqualTo("a"));
        }
    }

    [TestCase("a\n{\n\"k\" \"v\n}", 3, "Quoted string isn't closed before the end of the line")]
    [TestCase("a\n{\n\"k\" \"v\r\n}", 3, "Quoted string isn't closed before the end of the line")]
    [TestCase("a { \"k\" \"v", 1, "Quoted string isn't closed before the end of the file")]
    [TestCase("a\n{\n\"k\" \"v\"\n", 1, "Block 'a' is never closed")]
    [TestCase("a { }\n}", 2, "'}' without a matching '{'")]
    [TestCase("\n{ }", 2, "'{' without a block name before it")]
    [TestCase("a { \"k\" }", 1, "Expected a quoted value or '{' after 'k', got '}'")]
    [TestCase("a { \"k\"\n\n", 3, "Expected a quoted value or '{' after 'k', got the end of the file")]
    [TestCase("a\nb\n{ }", 2, "Expected a quoted value or '{' after 'a', got 'b'")]
    public void ReportsErrorLine(string text, int line, string message)
    {
        VmfParseException ex = Assert.Throws<VmfParseException>(() => VmfReader.Parse(text));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ex.Line, Is.EqualTo(line));
            Assert.That(ex.Message, Is.EqualTo($"Line {line}: {message}"));
        }
    }

    [Test]
    public void ReadsTriggerMakerVmf()
    {
        using FileStream stream = File.OpenRead(TestAssets.TriggerMakerVmf);
        VmfNode root = VmfReader.Parse(stream);

        List<VmfNode> entities = [.. root.ChildrenNamed("entity")];
        VmfNode world = root.ChildrenNamed("world").Single();
        VmfNode teleport = entities.Single(e => e.Get("targetname") == "tm_23_teleport_outputs");
        VmfNode side = world.ChildrenNamed("solid").First().ChildrenNamed("side").First();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.Children.Select(c => c.Name).Distinct(), Is.EqualTo(TriggerMakerVmfBlocks));
            Assert.That(entities, Has.Count.EqualTo(42));
            Assert.That(entities.Sum(e => e.ChildrenNamed("solid").Count()), Is.EqualTo(38));
            Assert.That(
                entities.SelectMany(e => e.ChildrenNamed("solid")).Sum(s => s.ChildrenNamed("side").Count()),
                Is.EqualTo(237)
            );
            Assert.That(world.ChildrenNamed("solid").Count(), Is.EqualTo(20));
            Assert.That(side.ChildrenNamed("point_data").Count(), Is.EqualTo(1));
            Assert.That(side.Get("plane"), Does.Match(@"^\(.+\) \(.+\) \(.+\)$"));
            Assert.That(
                teleport.ChildrenNamed("connections").Single().KeyValues.Select(kv => (kv.Key, kv.Value, kv.Line)),
                Is.EqualTo(
                    new[]
                    {
                        ("OnStartTouch", "existing_trigger\u001bDisable\u001b\u001b0.5\u001b-1", 7492),
                        ("OnEndTouch", "!activator\u001bAddOutput\u001bgravity 0.5\u001b0\u001b1", 7493),
                        ("OnStartTouch", "existing_trigger\u001bEnable\u001b\u001b2\u001b-1", 7494),
                    }
                )
            );
        }
    }
}
