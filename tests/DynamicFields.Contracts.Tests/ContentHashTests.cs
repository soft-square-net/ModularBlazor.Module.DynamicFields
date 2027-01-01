using System.Text.Json;
using soft.square.net.DynamicFields.Contracts;

namespace soft.square.net.DynamicFields.Contracts.Tests;

/// <summary>
/// The content hash of <c>POST /content/validate-partial</c> (docs/partial-validate.md): fixed vectors another
/// implementation can check itself against, and what the hash does and does not depend on.
/// </summary>
public sealed class ContentHashTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static ContentNode Paragraph(string content = """{ "text": "<p>Hi</p>", "b": [1.50, true, null] }""") =>
        new("block.paragraph", 1, Json(content), Json("""{"align":"center"}"""), null, "n1");

    // The vectors were computed apart from this code, by hashing the canonical text with Python's hashlib.

    [Fact]
    public void A_leaf_is_hashed_as_its_canonical_text()
    {
        ContentHash.NodeText(Paragraph(), []).ShouldBe(
            """{"children":[],"content":{"b":[1.50,true,null],"text":"<p>Hi</p>"},"field":"block.paragraph","fieldVersion":1,"nodeId":"n1","style":{"align":"center"}}""");
        ContentHash.Of(Paragraph()).ShouldBe("df1c550218e6dcb8898cfb024512f224d26294fc537c72cc20bfa6f82405da0f");
    }

    [Fact]
    public void A_parent_covers_its_children_by_their_hashes()
    {
        var post = new ContentNode("post.news", 1, Json("{\"headline\":\"\\u00dcn\u00efcode \\\"q\\\"\\n\"}"), default, [Paragraph()]);

        ContentHash.NodeText(post, [ContentHash.Of(Paragraph())]).ShouldBe(
            "{\"children\":[\"df1c550218e6dcb8898cfb024512f224d26294fc537c72cc20bfa6f82405da0f\"],\"content\":{\"headline\":\"Ünïcode \\\"q\\\"\\n\"},\"field\":\"post.news\",\"fieldVersion\":1}");
        ContentHash.Of(post).ShouldBe("f725177802a7aaf4dde9f995773a13fc1377838024c19082e18edead9779e377");
        var subtrees = ContentHash.Subtrees(post);
        subtrees.Count.ShouldBe(2);
        subtrees[""].ShouldBe("f725177802a7aaf4dde9f995773a13fc1377838024c19082e18edead9779e377");
        subtrees["/children/0"].ShouldBe("df1c550218e6dcb8898cfb024512f224d26294fc537c72cc20bfa6f82405da0f");
    }

    [Fact]
    public void Key_order_white_space_and_string_escapes_do_not_change_it() =>
        ContentHash.Of(Paragraph("""
            {
              "b" : [ 1.50 , true , null ],
              "text": "\u003cp\u003eHi</p>"
            }
            """)).ShouldBe(ContentHash.Of(Paragraph()));

    [Theory]
    [InlineData("""{ "text": "<p>Hi</p>", "b": [1.5, true, null] }""")]    // a number's text
    [InlineData("""{ "text": "<p>Hi</p>", "b": [true, 1.50, null] }""")]   // an array's order
    [InlineData("""{ "text": "<p>Hi</p> ", "b": [1.50, true, null] }""")]  // a string's value
    [InlineData("""{ "text": "<p>Hi</p>", "b": [1.50, true, null], "b": 2 }""")] // a repeated name
    [InlineData("""{ "text": "<p>Hi</p>" }""")]
    public void Any_change_of_a_value_changes_it(string content) =>
        ContentHash.Of(Paragraph(content)).ShouldNotBe(ContentHash.Of(Paragraph()));

    [Fact]
    public void Field_version_id_style_and_children_change_it()
    {
        var hash = ContentHash.Of(Paragraph());
        ContentHash.Of(Paragraph() with { FieldVersion = 2 }).ShouldNotBe(hash);
        ContentHash.Of(Paragraph() with { NodeId = null }).ShouldNotBe(hash);
        ContentHash.Of(Paragraph() with { Style = default }).ShouldNotBe(hash);
        ContentHash.Of(Paragraph() with { Style = Json("null") }).ShouldBe(ContentHash.Of(Paragraph() with { Style = default })); // no style, either way
        ContentHash.Of(Paragraph() with { Children = [] }).ShouldBe(hash); // no children and an empty list are one
        ContentHash.Of(Paragraph() with { Children = [Paragraph()] }).ShouldNotBe(hash);
    }

    [Fact]
    public void Only_changed_subtrees_travel_in_full()
    {
        var before = new ContentNode("post.news", 1, Json("""{"headline":"A"}"""), default, [Paragraph(), Paragraph("""{"text":"2"}""")]);
        var after = before with { Children = [Paragraph("""{"text":"2"}"""), Paragraph("""{"text":"3"}""")] }; // moved, and one new

        var tree = PartialTree.Against(after, ContentHash.Subtrees(before).Values);

        tree.Root.Hash.ShouldBeNull();
        tree.Root.Field.ShouldBe("post.news");
        tree.Root.Children![0].ShouldBe(PartialNode.Stub(ContentHash.Of(Paragraph("""{"text":"2"}"""))));
        tree.Root.Children[1].Hash.ShouldBeNull();
        tree.Root.Children[1].Content!.Value.GetProperty("text").GetString().ShouldBe("3");
        PartialTree.Against(before, ContentHash.Subtrees(before).Values).Root.ShouldBe(PartialNode.Stub(ContentHash.Of(before)));
        PartialTree.Full(before).Root.Children!.ShouldAllBe(c => c.Hash == null);
    }
}
