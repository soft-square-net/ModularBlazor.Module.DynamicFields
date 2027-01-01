using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>Unsaved changes in the edit dialog are kept in the browser and offered back: the store's rules, then the dialog.</summary>
public sealed class EditorDraftsTests : BunitContext
{
    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class Memory : IDraftStorage
    {
        public Dictionary<string, string> Items { get; } = [];
        public Task<string?> GetAsync(string key) => Task.FromResult(Items.GetValueOrDefault(key));
        public Task SetAsync(string key, string value) { Items[key] = value; return Task.CompletedTask; }
        public Task RemoveAsync(string key) { Items.Remove(key); return Task.CompletedTask; }
    }

    private readonly Memory _memory = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero));
    private EditorDrafts Drafts => new(_memory, _clock);
    private static readonly object Typed = new { caption = "Typed" };
    private static readonly object NoStyle = new { };

    [Fact]
    public void TheKeyTellsUsersTenantsAndNodesApart_AndThereIsNoneForANewNodeOrNoUser()
    {
        var a = EditorDrafts.KeyOf("t", "u1", "block.image", "n1", "42", "ar");
        a.ShouldNotBe(EditorDrafts.KeyOf("t", "u2", "block.image", "n1", "42", "ar"));
        a.ShouldNotBe(EditorDrafts.KeyOf("t2", "u1", "block.image", "n1", "42", "ar"));
        a.ShouldNotBe(EditorDrafts.KeyOf("t", "u1", "block.image", "n2", "42", "ar"));
        a.ShouldNotBe(EditorDrafts.KeyOf("t", "u1", "block.image", "n1", "42", "en"));
        EditorDrafts.KeyOf("t", "u1", "block.image", null, null, "ar").ShouldBeNull();
        EditorDrafts.KeyOf("t", "u1", "block.image", null, "42", "ar").ShouldNotBeNull(); // a post's own values
        a.ShouldNotBe(EditorDrafts.KeyOf("t", "u1", "block.image", "n1", "42", "ar", "seo"));
        EditorDrafts.KeyOf("t", null, "block.image", "n1", "42", "ar").ShouldBeNull();
    }

    [Fact]
    public async Task ChangedValuesAreKeptAndFound_ValuesBackAtWhatWasSavedForgetTheDraft()
    {
        var original = EditorDrafts.SnapshotOf(new { caption = "Old" }, NoStyle);

        await Drafts.KeepAsync("k", original, Typed, NoStyle);
        var found = await Drafts.FindAsync("k", original);

        found.ShouldNotBeNull();
        found.Content.GetProperty("caption").GetString().ShouldBe("Typed");
        found.SavedAt.ShouldBe(_clock.GetUtcNow());

        await Drafts.KeepAsync("k", original, new { caption = "Old" }, NoStyle);
        _memory.Items.ShouldBeEmpty();
        (await Drafts.FindAsync("k", original)).ShouldBeNull();
    }

    [Fact]
    public async Task ADraftOlderThanAWeekDamagedOrSameAsSavedIsNotOffered_AndIsRemoved()
    {
        var original = EditorDrafts.SnapshotOf(new { caption = "Old" }, NoStyle);
        await Drafts.KeepAsync("old", original, Typed, NoStyle);
        _clock.Advance(EditorDrafts.MaxAge + TimeSpan.FromMinutes(1));
        (await Drafts.FindAsync("old", original)).ShouldBeNull();
        _memory.Items.ShouldNotContainKey("old");

        _memory.Items["bad"] = "{not json";
        (await Drafts.FindAsync("bad", original)).ShouldBeNull();
        _memory.Items.ShouldNotContainKey("bad");

        await Drafts.KeepAsync("same", "other", Typed, NoStyle);
        (await Drafts.FindAsync("same", EditorDrafts.SnapshotOf(Typed, NoStyle))).ShouldBeNull();
        _memory.Items.ShouldNotContainKey("same");
    }

    // ───────────── the dialog ─────────────

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed class Reference(object parameters) : IDialogReference
    {
        public string Id => "Module.DynamicFields/edit-content";
        public JsonElement? Parameters { get; } = JsonSerializer.SerializeToElement(parameters, Web);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(Web) : default;
        public void Close(object? data = null) { }
        public void Cancel() { }
    }

    private sealed class Api : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var field = new FieldSnapshot
            {
                Key = "block.image", Version = 2, Title = "Image", SchemaType = "ImageObject", Style = [], Children = [],
                Properties = [new FieldProperty { Key = "caption", Label = "Caption", Kind = PropertyKind.Text }]
            };
            var empty = JsonSerializer.SerializeToElement(new { });
            var body = new FieldVersionDto { Field = field, PublishedBy = "me", ContentSchema = empty, StyleSchema = empty, Schema = empty };
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, Web), System.Text.Encoding.UTF8, "application/json")
            });
        }
    }


    public EditorDraftsTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Api()) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static Task<AuthenticationState> Signed() => Task.FromResult(new AuthenticationState(
        new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "u1"), new Claim("tenant", "acme")], "test"))));

    private IRenderedComponent<EditContentDialog> Dialog(string? stored, bool signedIn = true, string? nodeId = "n1", string? postId = "42")
    {
        JSInterop.Setup<string?>("localStorage.getItem", _ => true).SetResult(stored);
        JSInterop.SetupVoid("localStorage.removeItem", _ => true).SetVoidResult();
        var reference = new Reference(new { field = "block.image", content = new { caption = "Old" }, nodeId, postId, culture = "ar" });
        return Render<EditContentDialog>(p =>
        {
            p.AddCascadingValue<IDialogReference>(reference);
            if (signedIn) p.AddCascadingValue(Signed());
        });
    }

    private static string StoredDraft(string typed) => JsonSerializer.Serialize(new
    {
        savedAt = new DateTimeOffset(2026, 12, 27, 9, 30, 0, TimeSpan.Zero),
        content = new { caption = typed }, style = new { }, snapshot = "something else"
    });

    [Fact]
    public void ADraftIsOfferedAndRestoringPutsItsValuesInTheForm()
    {
        var cut = Dialog(StoredDraft("Typed before the tab closed"));
        cut.WaitForAssertion(() => cut.Find("[data-draft-offer]"));
        cut.Find("input").GetAttribute("value").ShouldBe("Old");

        cut.Find("[data-draft-restore]").Click();

        cut.FindAll("[data-draft-offer]").ShouldBeEmpty();
        cut.Find("input").GetAttribute("value").ShouldBe("Typed before the tab closed");
    }

    [Fact]
    public void DiscardingRemovesTheDraft()
    {
        var cut = Dialog(StoredDraft("Typed"));
        cut.WaitForAssertion(() => cut.Find("[data-draft-offer]"));

        cut.Find("[data-draft-discard]").Click();

        cut.FindAll("[data-draft-offer]").ShouldBeEmpty();
        cut.Find("input").GetAttribute("value").ShouldBe("Old");
        JSInterop.Invocations["localStorage.removeItem"].ShouldNotBeEmpty();
    }

    [Fact]
    public void NothingIsOfferedWithoutADraft_ANodeOrPost_OrASignedInUser()
    {
        var none = Dialog(null);
        none.WaitForAssertion(() => none.Find("input"));
        none.FindAll("[data-draft-offer]").ShouldBeEmpty();

        var newNode = Dialog(StoredDraft("Typed"), nodeId: null, postId: null);
        newNode.WaitForAssertion(() => newNode.Find("input"));
        newNode.FindAll("[data-draft-offer]").ShouldBeEmpty();

        var anonymous = Dialog(StoredDraft("Typed"), signedIn: false);
        anonymous.WaitForAssertion(() => anonymous.Find("input"));
        anonymous.FindAll("[data-draft-offer]").ShouldBeEmpty();
    }
}
