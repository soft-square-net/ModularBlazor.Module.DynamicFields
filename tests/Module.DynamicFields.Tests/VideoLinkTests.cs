using System.Net;
using System.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using System.Text.Json;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// A video value and the first frame the editor shows stay good for as long as the page is open: Storage's short-lived
/// link (10 minutes by default) is asked again before it expires, a video that is playing is not interrupted, and a
/// paused one gets the new link at the time it stopped at.
/// </summary>
public sealed class VideoLinkTests : BunitContext
{
    private const string Video = "0193a000-0000-7000-8000-000000000002";
    private const string Poster = "0193a000-0000-7000-8000-000000000003";

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);
        public List<(Manual Timer, TimeSpan Due)> Timers { get; } = [];
        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Manual(() => callback(state));
            Timers.Add((timer, dueTime));
            return timer;
        }
    }

    private sealed class Manual(Action fire) : ITimer
    {
        public bool Disposed { get; private set; }
        public void Fire() { if (!Disposed) fire(); }
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() => Disposed = true;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    /// <summary>Storage: every ask for a file gets a new link ("?sig=n" of that file), good for ten minutes from the (fake) clock.</summary>
    private sealed class Storage(Clock clock) : HttpMessageHandler
    {
        public Dictionary<string, int> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (!path.EndsWith("/link", StringComparison.Ordinal)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var id = path.Split('/')[^2];
            Asked[id] = Asked.GetValueOrDefault(id) + 1;
            var body = $$"""{ "url": "https://files.test/{{id[^1]}}?sig={{Asked[id]}}", "expiresAt": "{{clock.Now.AddMinutes(10):O}}" }""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private readonly Clock _clock = new();
    private readonly Storage _storage;

    public VideoLinkTests()
    {
        _storage = new Storage(_clock);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_storage) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddLocalization();
        Services.AddSingleton<MudTailRuntime>();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // ── the first frame of a video (AssetPreview) ──

    private static ContentEditorState State()
    {
        var field = new FieldSnapshot
        {
            Key = "block.video", Version = 1, Title = "Video", SchemaType = "VideoObject",
            Properties = [new() { Key = "video", Label = "Video", Kind = PropertyKind.Asset }],
            Style = [], Children = []
        };
        var state = new ContentEditorState(field, JsonSerializer.SerializeToElement(new { video = Video }), null);
        state.Files[Video] = new PickedFile(Video, "a.mp4", ContentType: "video/mp4");
        state.Files[Poster] = new PickedFile(Poster, "a.png", ContentType: "image/png");
        return state;
    }

    private IRenderedComponent<AssetPreview> Frame(ContentEditorState state) =>
        Render<AssetPreview>(p => p.Add(c => c.State, state).Add(c => c.FileId, Video).Add(c => c.PosterId, Poster));

    [Fact]
    public void The_video_and_its_poster_are_asked_again_before_they_expire()
    {
        var frame = Frame(State());
        frame.Find("video").GetAttribute("src").ShouldBe("https://files.test/2?sig=1");
        frame.Find("video").GetAttribute("poster").ShouldBe("https://files.test/3?sig=1");
        _clock.Timers.Count.ShouldBe(2);
        _clock.Timers.ShouldAllBe(t => t.Due == TimeSpan.FromMinutes(8));

        _clock.Now += TimeSpan.FromMinutes(8);
        foreach (var (timer, _) in _clock.Timers.ToArray()) frame.InvokeAsync(timer.Fire);

        frame.WaitForAssertion(() =>
        {
            frame.Find("video").GetAttribute("src").ShouldBe("https://files.test/2?sig=2");
            frame.Find("video").GetAttribute("poster").ShouldBe("https://files.test/3?sig=2");
        });
    }

    [Fact]
    public void A_first_frame_that_fails_to_load_is_asked_for_again()
    {
        var frame = Frame(State());
        _clock.Now += TimeSpan.FromMinutes(11);

        frame.Find("video").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        frame.WaitForAssertion(() => frame.Find("video").GetAttribute("src").ShouldBe("https://files.test/2?sig=2"));
    }

    [Fact]
    public void Public_addresses_of_the_video_and_poster_never_ask_Storage()
    {
        var state = State();
        state.Files[Video] = state.Files[Video] with { PublicUrl = "https://cdn.test/a.mp4" };
        state.Files[Poster] = state.Files[Poster] with { PublicUrl = "https://cdn.test/a.png" };

        var frame = Frame(state);

        frame.Find("video").GetAttribute("src").ShouldBe("https://cdn.test/a.mp4");
        frame.Find("video").GetAttribute("poster").ShouldBe("https://cdn.test/a.png");
        _storage.Asked.ShouldBeEmpty();
        _clock.Timers.ShouldBeEmpty();
    }

    // ── the player of a video value (VideoValue, the browser's own player: MudTail is not there) ──

    private bool _paused = true;
    private double _time = 42.5;
    private readonly List<(string Property, string? Value)> _set = [];

    private IRenderedComponent<VideoValue> Player(string? known = null)
    {
        JSInterop.Setup<string>("Reflect.get", a => a.Arguments[1] as string == "src").SetResult("https://files.test/2?sig=1");
        JSInterop.Setup<bool>("Reflect.get", a => a.Arguments[1] as string == "paused").SetResult(_paused);
        JSInterop.Setup<double>("Reflect.get", a => a.Arguments[1] as string == "currentTime").SetResult(_time);
        JSInterop.SetupVoid("Reflect.set", a =>
        {
            _set.Add((a.Arguments[1] as string ?? "", Convert.ToString(a.Arguments[2], System.Globalization.CultureInfo.InvariantCulture)));
            return true;
        }).SetVoidResult();
        return Render<VideoValue>(p => p.Add(c => c.FileId, Video).Add(c => c.KnownUrl, known));
    }

    private void Due(IRenderedComponent<VideoValue> player)
    {
        _clock.Now += TimeSpan.FromMinutes(8);
        var (timer, _) = _clock.Timers[^1];
        player.InvokeAsync(timer.Fire);
    }

    [Fact]
    public void A_paused_video_gets_the_new_link_at_the_time_it_stopped_at()
    {
        _paused = true;
        var player = Player();
        player.WaitForAssertion(() => player.Find("video").GetAttribute("src").ShouldBe("https://files.test/2?sig=1"));

        Due(player);

        player.WaitForAssertion(() => _set.ShouldBe([("src", "https://files.test/2?sig=2"), ("currentTime", "42.5")]));
        // the browser's player is not rendered again with the new address (that would reload it from the start)
        player.Find("video").GetAttribute("src").ShouldBe("https://files.test/2?sig=1");
    }

    [Fact]
    public void A_playing_video_is_not_interrupted_and_is_asked_for_again_later()
    {
        _paused = false;
        var player = Player();
        player.WaitForAssertion(() => player.Find("video").ShouldNotBeNull());
        var timers = _clock.Timers.Count;

        Due(player);

        player.WaitForAssertion(() => _clock.Timers.Count.ShouldBe(timers + 1)); // waits, then looks again
        _clock.Timers[^1].Due.ShouldBe(FileLinks.Shortest);
        _set.ShouldBeEmpty();
        _storage.Asked[Video].ShouldBe(1);

        _paused = true; // it was paused meanwhile
        JSInterop.Setup<bool>("Reflect.get", a => a.Arguments[1] as string == "paused").SetResult(true);
        Due(player);

        player.WaitForAssertion(() => _set.Count.ShouldBe(2));
        _storage.Asked[Video].ShouldBe(2);
    }

    [Fact]
    public void A_video_that_fails_to_load_gets_a_new_link_and_goes_on_from_where_it_was()
    {
        _paused = false;
        var player = Player();
        player.WaitForAssertion(() => player.Find("video").ShouldNotBeNull());
        _clock.Now += TimeSpan.FromMinutes(11);

        player.Find("video").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        player.WaitForAssertion(() => _set.ShouldBe([("src", "https://files.test/2?sig=2"), ("currentTime", "42.5")]));
        JSInterop.VerifyInvoke("play");
    }

    [Fact]
    public void A_public_address_is_never_renewed()
    {
        var player = Player("https://cdn.test/a.mp4");
        player.WaitForAssertion(() => player.Find("video").GetAttribute("src").ShouldBe("https://cdn.test/a.mp4"));

        player.Find("video").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        _storage.Asked.ShouldBeEmpty();
        _clock.Timers.ShouldBeEmpty();
        _set.ShouldBeEmpty();
    }
}
