using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Pages;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The Fields page's starter updates against a fake API (bUnit): the "updates available" badge counts what waits, the
/// preview lists each field's additions and the conflicts left out, and Apply sends the field (or all of them).
/// </summary>
public sealed class StarterUpdatesPageTests : BunitContext
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed class Api : HttpMessageHandler
    {
        public List<string> Applied { get; } = [];

        public static StarterUpdatesReport Waiting => new()
        {
            DryRun = true,
            Available = 3,
            Installed = ["block.embed", "block.factbox", "block.correction"],
            Updates =
            [
                new StarterUpdateDto
                {
                    Key = "block.section", Title = "Section", FromVersion = 2, ToVersion = 3,
                    AddChildren = ["block.embed", "block.factbox"], AddProperties = [], AddStyle = [], AddGroups = [],
                    Conflicts = [new StarterConflict { Part = "child", Key = "block.correction", Code = "removed-by-you", Message = "…" }]
                }
            ],
            Repins = [new StarterRepinDto { Key = "post.news", FromVersion = 1, ToVersion = 2, Children = ["block.body"] }]
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/starter-fields/updates/apply", StringComparison.Ordinal))
                Applied.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            object body = path switch
            {
                _ when path.EndsWith("/starter-fields/updates/apply", StringComparison.Ordinal) => new StarterUpdatesReport
                {
                    Available = 3, Installed = [], Updates = Waiting.Updates, Repins = Waiting.Repins
                },
                _ when path.EndsWith("/starter-fields/updates", StringComparison.Ordinal) => Applied.Count == 0
                    ? Waiting
                    : new StarterUpdatesReport { DryRun = true, Available = 0, Installed = [], Updates = [], Repins = [] },
                _ => new FieldPage { Items = [], Page = 1, PageSize = 25, Total = 0 },
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json")
            };
        }
    }

    private readonly Api _api = new();

    public StarterUpdatesPageTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    [Fact]
    public void TheBadgeCountsTheWaitingUpdatesAndThePreviewListsThem()
    {
        var cut = Render<Fields>();
        cut.WaitForAssertion(() => cut.Find("[data-df-updates-badge]").TextContent.Trim().ShouldBe("3"));

        cut.Find("[data-df-updates-badge]").Closest("button")!.Click();

        var section = cut.Find("[data-df-starter-update='block.section']");
        section.TextContent.ShouldContain("block.embed, block.factbox");
        section.TextContent.ShouldContain("2 → 3");
        section.QuerySelector("[data-df-conflict='removed-by-you']")!.TextContent.ShouldContain("block.correction");
        cut.Find("[data-df-starter-repin='post.news']").TextContent.ShouldContain("block.body");
        cut.Find("[data-df-starter-updates]").TextContent.ShouldContain("block.embed, block.factbox, block.correction");
    }

    [Fact]
    public void ApplyingOneFieldSendsItsKeyAndClearsTheBadge()
    {
        var cut = Render<Fields>();
        cut.WaitForAssertion(() => cut.Find("[data-df-updates-badge]"));
        cut.Find("[data-df-updates-badge]").Closest("button")!.Click();

        cut.Find("[data-df-starter-update='block.section'] button").Click();

        cut.WaitForAssertion(() => _api.Applied.ShouldHaveSingleItem());
        using var sent = JsonDocument.Parse(_api.Applied[0]);
        sent.RootElement.GetProperty("keys").EnumerateArray().Select(k => k.GetString()).ShouldBe(["block.section"]);
        sent.RootElement.GetProperty("dryRun").GetBoolean().ShouldBeFalse();
        cut.WaitForAssertion(() => cut.FindAll("[data-df-updates-badge]").ShouldBeEmpty());
    }
}
