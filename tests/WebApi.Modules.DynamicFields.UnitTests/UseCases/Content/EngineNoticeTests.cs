using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Configurations;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Engine;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>Q1 (2026-12-08): the startup line about the engine, and compare's difference count for the Host Modules hint.</summary>
public sealed class EngineNoticeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "df-engine-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private string JournalPath => Path.Combine(_folder, "App_Data", "engine-differences.json");

    // ---- the startup line ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Compare_logs_one_warning_at_startup_saying_how_to_switch()
    {
        var log = new TestLog();
        var journal = new EngineDifferenceJournal(null, new TestClock());
        journal.Record();
        journal.Record();

        await Notice(ValidationEngine.Compare, journal, log).StartAsync(CancellationToken.None);

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("DynamicFields:ValidationEngine=compare", entry.Message);
        Assert.Contains("DynamicFields:ValidationEngine=schema", entry.Message);
        Assert.Contains("Host Modules page", entry.Message);
        Assert.Contains("2 difference(s) in the last 30 days", entry.Message);
        Assert.Contains("last 2026-11-20 09:00 UTC", entry.Message);
    }

    [Fact]
    public async Task Legacy_logs_one_information_line()
    {
        var log = new TestLog();

        await Notice(ValidationEngine.Legacy, new EngineDifferenceJournal(null), log).StartAsync(CancellationToken.None);

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("DynamicFields:ValidationEngine=schema", entry.Message);
        Assert.Contains("Host Modules page", entry.Message);
    }

    [Fact]
    public async Task Schema_logs_nothing()
    {
        var log = new TestLog();

        await Notice(ValidationEngine.Schema, new EngineDifferenceJournal(null), log).StartAsync(CancellationToken.None);

        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Compare_with_no_difference_says_never()
    {
        var log = new TestLog();

        EngineNotice.Log(log, ValidationEngine.Compare, new EngineDifferenceJournal(null, new TestClock()).Summary());

        Assert.Contains("0 difference(s) in the last 30 days, last never", Assert.Single(log.Entries).Message);
    }

    // ---- the difference count -----------------------------------------------------------------------------------------

    [Fact]
    public void Compare_counts_each_disagreement_and_failure_in_the_journal()
    {
        var clock = new TestClock();
        var journal = new EngineDifferenceJournal(null, clock);
        var validator = Validator(ValidationEngine.Compare, journal);

        // Agreement: nothing counted.
        validator.ValidateValues(At, Json("""{ "at": "a" }"""), Json("{}"));
        Assert.Equal(0, journal.Summary().Count);

        // The one deliberate difference (an id padded past its limit): counted, twice for two checks.
        validator.ValidateValues(At, Json(PaddedId), Json("{}"));
        clock.Advance(TimeSpan.FromHours(1));
        validator.Validate(Node("block.at", PaddedId), (k, _) => k == At.Key ? At : null);
        var summary = journal.Summary();
        Assert.Equal(2, summary.Count);
        Assert.Equal(clock.Now, summary.Last);
    }

    [Fact]
    public void Schema_and_legacy_count_nothing()
    {
        var journal = new EngineDifferenceJournal(null);
        foreach (var engine in new[] { ValidationEngine.Schema, ValidationEngine.Legacy })
            Validator(engine, journal).ValidateValues(At, Json(PaddedId), Json("{}"));
        Assert.Equal(0, journal.Summary().Count);
    }

    [Fact]
    public void Summary_counts_the_last_30_days_only_and_keeps_the_last_date()
    {
        var clock = new TestClock();
        var journal = new EngineDifferenceJournal(null, clock);
        journal.Record();                       // day 0
        clock.Advance(TimeSpan.FromDays(10));
        journal.Record();                       // day 10
        journal.Record();
        var last = clock.Now;

        clock.Advance(TimeSpan.FromDays(19));   // day 29: all three are inside 30 days (today included)
        Assert.Equal(3, journal.Summary().Count);

        clock.Advance(TimeSpan.FromDays(1));    // day 30: day 0 left the window
        var summary = journal.Summary();
        Assert.Equal(2, summary.Count);
        Assert.Equal(30, summary.Days);
        Assert.Equal(last, summary.Last);
        Assert.Equal(TestClock.Start, summary.Since);

        clock.Advance(TimeSpan.FromDays(20));   // day 50: none in the window, the last date stays
        summary = journal.Summary();
        Assert.Equal(0, summary.Count);
        Assert.Equal(last, summary.Last);
    }

    [Fact]
    public void Journal_is_kept_across_restarts_in_its_file()
    {
        var clock = new TestClock();
        using (var journal = new EngineDifferenceJournal(JournalPath, clock))
        {
            journal.Record();                   // the first one is written at once
            journal.Record();                   // within the save interval: written on dispose
        }
        Assert.True(File.Exists(JournalPath));

        clock.Advance(TimeSpan.FromDays(1));
        var again = new EngineDifferenceJournal(JournalPath, clock);
        var summary = again.Summary();
        Assert.Equal(2, summary.Count);
        Assert.Equal(TestClock.Start, summary.Last);
        Assert.Equal(TestClock.Start, summary.Since);
    }

    [Fact]
    public void Journal_drops_days_older_than_it_keeps()
    {
        var clock = new TestClock();
        using (var journal = new EngineDifferenceJournal(JournalPath, clock))
        {
            journal.Record();
            clock.Advance(TimeSpan.FromDays(EngineDifferenceJournal.KeepDays + 1));
            journal.Record();
        }

        using var file = JsonDocument.Parse(File.ReadAllText(JournalPath));
        Assert.Single(file.RootElement.GetProperty("days").EnumerateObject());
    }

    [Fact]
    public void Unreadable_journal_starts_again_in_memory()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(JournalPath)!);
        File.WriteAllText(JournalPath, "not json");
        var log = new TestLog();

        var journal = new EngineDifferenceJournal(JournalPath, new TestClock(), log);

        Assert.Equal(0, journal.Summary().Count);
        Assert.Equal(LogLevel.Warning, Assert.Single(log.Entries).Level);
    }

    // ---- the endpoints' answers ---------------------------------------------------------------------------------------

    [Fact]
    public void Status_names_the_engine_and_the_count()
    {
        var journal = new EngineDifferenceJournal(null, new TestClock());
        journal.Record();

        var status = GetEngineStatus.Status(new DynamicFieldsOptions { ValidationEngine = ValidationEngine.Compare }, journal);

        Assert.Equal("compare", status.Engine);
        Assert.Equal(1, status.Differences);
        Assert.Equal(30, status.Days);
        Assert.Equal(TestClock.Start, status.LastDifference);
    }

    [Theory]
    [InlineData(ValidationEngine.Compare, "compare")]
    [InlineData(ValidationEngine.Schema, null)]
    [InlineData(ValidationEngine.Legacy, null)]
    public void Badge_shows_only_on_compare(ValidationEngine engine, string? text)
    {
        var badge = GetEngineBadge.Badge(engine);
        Assert.Equal(0, badge.Count);
        Assert.Equal(text, badge.Text);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------

    // The engines' one deliberate difference (EngineParityTests): an id padded past 128 characters, which the legacy
    // rules measure trimmed.
    private static readonly FieldSnapshot At = Publish("block.at",
        Paragraph() with { CanBeRoot = true, Properties = [new("at", "At", PropertyKind.Asset)] }, new Dictionary<string, int>());

    private static readonly string PaddedId =
        $$"""{ "at": "{{new string(' ', 2)}}{{new string('a', ContentTreeValidator.MaxIdLength)}}" }""";

    private static EngineStartupNotice Notice(ValidationEngine engine, EngineDifferenceJournal journal, TestLog log) =>
        new(Options.Create(new DynamicFieldsOptions { ValidationEngine = engine }), journal, LoggerFactory.Create(b => b.AddProvider(log)));

    private static ContentValidator Validator(ValidationEngine engine, EngineDifferenceJournal journal) =>
        new(Options.Create(new DynamicFieldsOptions { ValidationEngine = engine }), LoggerFactory.Create(_ => { }), journal);

    private sealed class TestLog : ILogger, ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
    }
}
