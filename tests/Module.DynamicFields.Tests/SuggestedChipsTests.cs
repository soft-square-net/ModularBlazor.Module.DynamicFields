using System.Net;
using System.Text;
using System.Text.Json;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.Module.DynamicFields.Suggestions;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>SEO wave 8a: the "Suggested" chips of the Keyword and Term values, and the port to Module.Seo's suggestions.</summary>
public class SuggestedChipsTests
{
    // Module.Seo's answer to GET /api/seo/suggestions/{postId} (PostSuggestionsDto, web JSON).
    private const string SeoAnswer = """
    {
      "postId": "42", "version": 3, "culture": "ar", "computedAt": "2026-12-01T10:00:00Z",
      "suggestions": [
        { "conceptId": "c-cairo", "name": "القاهرة", "type": "Place", "score": 0.82,
          "reasons": ["In the headline", "3 times in the body"], "fits": ["about"], "value": "about",
          "sources": ["seo.text"], "key": "c-cairo" },
        { "conceptId": "c-nile", "name": "Nile", "score": 0.4, "reasons": ["Used with Cairo in 3 posts"],
          "fits": ["keywords"], "value": "keywords", "sources": ["seo.together"], "key": "c-nile" },
        { "conceptId": null, "name": "Grand Egyptian Museum", "type": "Museum", "score": 0.6, "reasons": ["AI: main subject"],
          "fits": ["keywords"], "value": "keywords", "sources": ["ai"], "key": "name:grand egyptian museum" },
        { "conceptId": "c-old", "name": "Old", "score": 0.9, "reasons": [], "value": "keywords", "key": "c-old" },
        { "conceptId": null, "name": "", "score": 0.5 },
        "not an object"
      ],
      "values": [ { "key": "about", "fits": "about", "multiple": true }, { "key": "keywords", "fits": "keywords", "multiple": true } ],
      "dismissed": [], "sources": []
    }
    """;

    private static IReadOnlyList<SuggestedConcept> Parsed() => SuggestedChips.Parse(JsonDocument.Parse(SeoAnswer).RootElement);

    private static ContentEditorState.ValueState Value(string key, PropertyKind kind, bool multiple, JsonElement? initial = null) =>
        new(new FieldProperty { Key = key, Label = key, Kind = kind, Multiple = multiple }, initial);

    [Fact]
    public void Parse_reads_seo_answer_and_skips_what_it_cannot_read()
    {
        var all = Parsed();
        Assert.Equal(4, all.Count);
        var cairo = all[0];
        Assert.Equal("c-cairo", cairo.ConceptId);
        Assert.Equal("القاهرة", cairo.Name);
        Assert.Equal("about", cairo.Value);
        Assert.Equal(0.82, cairo.Score);
        Assert.Equal("In the headline\n3 times in the body", cairo.ReasonsText);
        Assert.False(cairo.IsNew);

        var museum = all.Single(s => s.Name == "Grand Egyptian Museum");
        Assert.True(museum.IsNew);
        Assert.Equal("Museum", museum.Type);
        Assert.Equal("name:grand egyptian museum", museum.Key);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"suggestions\": 5}")]
    [InlineData("\"text\"")]
    public void Parse_answers_nothing_for_other_shapes(string json) =>
        Assert.Empty(SuggestedChips.Parse(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void ForValue_shows_only_the_value_s_suggestions_best_first_without_what_it_holds()
    {
        var chips = SuggestedChips.ForValue(Parsed(), "keywords", ["c-old", " "]);
        Assert.Equal(["Grand Egyptian Museum", "Nile"], chips.Select(c => c.Name));
        Assert.Equal(["القاهرة"], SuggestedChips.ForValue(Parsed(), "about", []).Select(c => c.Name));
        Assert.Empty(SuggestedChips.ForValue(Parsed(), "section", []));
        Assert.Empty(SuggestedChips.ForValue(null, "keywords", []));
    }

    [Fact]
    public void ForValue_shows_at_most_a_dozen()
    {
        var many = Enumerable.Range(0, 30).Select(i => new SuggestedConcept($"c{i}", $"n{i}", null, i / 100.0, [], "keywords", $"c{i}"));
        var chips = SuggestedChips.ForValue(many, "keywords", []);
        Assert.Equal(SuggestedChips.MaxChips, chips.Count);
        Assert.Equal("c29", chips[0].ConceptId);
    }

    [Fact]
    public void Add_puts_the_concept_after_a_multiple_value_s_items_once_dropping_blank_rows()
    {
        var value = Value("keywords", PropertyKind.Keyword, multiple: true);
        Assert.Equal([""], value.Items); // a new multiple value starts with one blank row
        Assert.True(SuggestedChips.Add(value, "c-nile"));
        Assert.True(SuggestedChips.Add(value, "c-cairo"));
        Assert.False(SuggestedChips.Add(value, "c-nile"));
        Assert.Equal(["c-nile", "c-cairo"], value.Items);
        Assert.Equal(["c-nile", "c-cairo"], SuggestedChips.Chosen(value));
    }

    [Fact]
    public void Add_replaces_a_single_value()
    {
        var value = Value("section", PropertyKind.Term, multiple: false, JsonDocument.Parse("\"t-1\"").RootElement);
        Assert.True(SuggestedChips.Add(value, "t-2"));
        Assert.Equal("t-2", value.Text);
        Assert.False(SuggestedChips.Add(value, "t-2"));
        Assert.False(SuggestedChips.Add(value, "  "));
    }

    [Theory]
    [InlineData("\"123\"", "123")]
    [InlineData("123", "123")]
    [InlineData("\"  \"", null)]
    [InlineData("null", null)]
    public void PostIdOf_takes_a_string_or_a_number(string json, string? expected) =>
        Assert.Equal(expected, SuggestedChips.PostIdOf(JsonDocument.Parse(json).RootElement));

    [Theory]
    [InlineData("{\"id\":\"c-9\"}", "c-9")]
    [InlineData("{\"conceptId\":17}", "17")]
    [InlineData("{\"ids\":[\"c-1\",\"c-2\"]}", "c-1")]
    [InlineData("{\"ids\":[]}", null)]
    [InlineData("{}", null)]
    public void CreatedId_reads_what_a_create_concept_dialog_answers(string json, string? expected) =>
        Assert.Equal(expected, SuggestedChips.CreatedId(JsonDocument.Parse(json).RootElement));

    // ───────────── the port: Module.Seo's API, or nothing ─────────────

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return answer(request);
        }
    }

    private static (SeoConceptSuggestions Source, Handler Handler) Seo(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var handler = new Handler(answer);
        return (new SeoConceptSuggestions(new HttpClient(handler) { BaseAddress = new Uri("https://gateway.test/") }), handler);
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Get_reads_module_seo_s_suggestions_for_the_post_and_language()
    {
        var (source, handler) = Seo(_ => Json(SeoAnswer));
        var found = await source.GetAsync("42", "ar");
        Assert.Equal(4, found.Count);
        Assert.Equal("https://gateway.test/api/seo/suggestions/42?culture=ar", handler.Seen.Single().Request.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]          // Module.Seo isn't installed: the gateway has no route
    [InlineData(HttpStatusCode.Forbidden)]         // may not read the post
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Get_answers_nothing_when_module_seo_does_not_answer(HttpStatusCode status)
    {
        var (source, _) = Seo(_ => Json("{\"title\":\"no\"}", status));
        Assert.Empty(await source.GetAsync("42", null));
    }

    [Fact]
    public async Task Get_answers_nothing_when_the_gateway_is_unreachable_or_the_body_is_not_json()
    {
        var (down, _) = Seo(_ => throw new HttpRequestException("refused"));
        Assert.Empty(await down.GetAsync("42", null));
        var (html, _) = Seo(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>", Encoding.UTF8, "text/html") });
        Assert.Empty(await html.GetAsync("42", null));
        Assert.Empty(await html.GetAsync("  ", null));
    }

    [Fact]
    public async Task Dismiss_posts_the_concept_id_or_the_new_name()
    {
        var (source, handler) = Seo(_ => Json("{}"));
        var all = Parsed();
        Assert.True(await source.DismissAsync("42", all[0]));
        Assert.True(await source.DismissAsync("42", all.Single(s => s.IsNew)));
        Assert.Equal("https://gateway.test/api/seo/suggestions/42/dismiss", handler.Seen[0].Request.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, handler.Seen[0].Request.Method);
        Assert.Equal("{\"conceptId\":\"c-cairo\"}", handler.Seen[0].Body);
        Assert.Equal("{\"name\":\"Grand Egyptian Museum\"}", handler.Seen[1].Body);
    }

    [Fact]
    public async Task Dismiss_answers_false_when_refused_or_unreachable()
    {
        var (refused, _) = Seo(_ => Json("{}", HttpStatusCode.Forbidden));
        Assert.False(await refused.DismissAsync("42", Parsed()[0]));
        var (down, _) = Seo(_ => throw new HttpRequestException("refused"));
        Assert.False(await down.DismissAsync("42", Parsed()[0]));
    }
}
