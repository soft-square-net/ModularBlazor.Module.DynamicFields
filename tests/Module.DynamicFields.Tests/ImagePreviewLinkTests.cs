using System.Net;
using System.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.Module.DynamicFields.Dialogs;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// An editor that stays open for longer than Storage's link lifetime (10 minutes by default) must keep its pictures:
/// the short-lived link is asked again before it expires, and when the browser fails to load it.
/// </summary>
public sealed class ImagePreviewLinkTests : BunitContext
{
    private const string File = "0193a000-0000-7000-8000-000000000001";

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

    /// <summary>Storage: every ask gets a new link, good for ten minutes from the (fake) clock.</summary>
    private sealed class Storage(Clock clock) : HttpMessageHandler
    {
        public int Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!request.RequestUri!.AbsolutePath.EndsWith("/link", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            Asked++;
            var body = $$"""{ "url": "https://files.test/a?sig={{Asked}}", "expiresAt": "{{clock.Now.AddMinutes(10):O}}" }""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private readonly Clock _clock = new();
    private readonly Storage _storage;

    public ImagePreviewLinkTests()
    {
        _storage = new Storage(_clock);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_storage) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    private IRenderedComponent<ImagePreview> Show(string? known = null) =>
        Render<ImagePreview>(p => p.Add(c => c.FileId, File).Add(c => c.KnownUrl, known));

    [Fact]
    public void The_link_is_asked_again_before_it_expires()
    {
        var preview = Show();
        preview.Find("img").GetAttribute("src").ShouldBe("https://files.test/a?sig=1");
        var (timer, due) = _clock.Timers.Single();
        due.ShouldBe(TimeSpan.FromMinutes(8)); // 10 minutes less the margin, never later than the longest wait

        _clock.Now += due;
        preview.InvokeAsync(timer.Fire);

        preview.WaitForAssertion(() => preview.Find("img").GetAttribute("src").ShouldBe("https://files.test/a?sig=2"));
        _clock.Timers.Count.ShouldBe(2); // and so on, for as long as the page is open
    }

    [Fact]
    public void A_picture_that_fails_to_load_is_asked_for_again_instead_of_going_blank()
    {
        var preview = Show();
        _clock.Now += TimeSpan.FromMinutes(11); // the browser's cache lost it, the link is dead

        preview.Find("img").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        preview.WaitForAssertion(() => preview.Find("img").GetAttribute("src").ShouldBe("https://files.test/a?sig=2"));
    }

    [Fact]
    public void A_link_that_fails_at_once_shows_the_placeholder_and_is_not_asked_for_in_a_loop()
    {
        var preview = Show();

        preview.Find("img").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        preview.FindAll("img").ShouldBeEmpty();
        preview.Find(".df-image-missing").ShouldNotBeNull();
        _storage.Asked.ShouldBe(1);
    }

    [Fact]
    public void A_public_address_never_asks_Storage()
    {
        var preview = Show("https://cdn.test/pic.png");
        preview.Find("img").TriggerEvent("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        preview.FindAll("img").ShouldBeEmpty();
        _storage.Asked.ShouldBe(0);
        _clock.Timers.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(10, 8 * 60)]  // the default lifetime: asked again after 8 minutes (Longest), well before 9
    [InlineData(3, 2 * 60)]   // a shorter lifetime: a minute before
    [InlineData(1, 30)]       // never in a tight loop
    [InlineData(-5, 30)]      // already past (the browser's clock is ahead)
    public void The_wait_follows_the_expiry_within_bounds(int minutesLeft, int seconds)
    {
        var now = DateTimeOffset.UnixEpoch;
        FileLinks.RefreshIn(now.AddMinutes(minutesLeft), now).ShouldBe(TimeSpan.FromSeconds(seconds));
        FileLinks.RefreshIn(null, now).ShouldBe(FileLinks.Longest);
    }
}
