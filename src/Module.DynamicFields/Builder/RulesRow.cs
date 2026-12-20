using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Builder;

/// <summary>
/// One value's rules as the Rules step edits them: mutable rows for the conditions, the comparisons and the messages,
/// turned back into the rules the API keeps (<see cref="ToModel"/>). What doesn't fit the value's kind any more (a
/// pattern on a value that became a date) is left out, as the builder does with the other limits.
/// </summary>
public sealed class RulesRow
{
    /// <summary>Whether the value is calculated. Off, <see cref="Formula"/> is kept while the builder is open, and not saved.</summary>
    public bool Calculated { get; set; }

    public string Formula { get; set; } = "";

    public ConditionRow Visible { get; } = new();
    public ConditionRow Enabled { get; } = new();
    public ConditionRow Required { get; } = new();

    public string Pattern { get; set; } = "";

    /// <summary>Whether the author chose to write a pattern of their own (the input shows before anything is typed). Not saved.</summary>
    public bool OwnPattern { get; set; }

    public int? MinItems { get; set; }
    public int? MaxItems { get; set; }
    public string Earliest { get; set; } = "";
    public string Latest { get; set; } = "";

    /// <summary>The extensions a file value takes, as they are typed: <c>.jpg, .png</c>.</summary>
    public string Extensions { get; set; } = "";

    public SizeRow MinSize { get; } = new();
    public SizeRow MaxSize { get; } = new();
    public int? MinWidth { get; set; }
    public int? MinHeight { get; set; }

    public List<ComparisonRow> Comparisons { get; } = [];

    /// <summary>The field's own words per rule (<see cref="Engine.RuleMessages"/>) and language.</summary>
    public Dictionary<string, MessageRow> Messages { get; } = new(StringComparer.Ordinal);

    public MessageRow Message(string rule) => Messages.TryGetValue(rule, out var row) ? row : Messages[rule] = new();

    public static RulesRow From(Engine.ValueRules? rules)
    {
        var row = new RulesRow();
        if (rules is null) return row;
        row.Calculated = rules.Formula is not null;
        row.Formula = rules.Formula ?? "";
        row.Visible.Load(rules.VisibleWhen);
        row.Enabled.Load(rules.EnabledWhen);
        row.Required.Load(rules.RequiredWhen);
        row.Pattern = rules.Pattern ?? "";
        row.MinItems = rules.MinItems;
        row.MaxItems = rules.MaxItems;
        row.Earliest = rules.Earliest ?? "";
        row.Latest = rules.Latest ?? "";
        row.Extensions = string.Join(", ", rules.Extensions ?? []);
        row.MinSize.Load(rules.MinSize);
        row.MaxSize.Load(rules.MaxSize);
        row.MinWidth = rules.MinWidth;
        row.MinHeight = rules.MinHeight;
        row.Comparisons.AddRange((rules.Compare ?? []).Select(c => new ComparisonRow
        {
            Op = c.Op, Other = c.Other, Message = MessageRow.From(c.Message)
        }));
        foreach (var (rule, texts) in rules.Messages ?? new Dictionary<string, IReadOnlyDictionary<string, string>>())
            row.Messages[rule] = MessageRow.From(texts);
        return row;
    }

    /// <summary>The rules as they are saved for a value of this kind; null when the value has none.</summary>
    public Engine.ValueRules? ToModel(string kind, bool multiple)
    {
        var date = kind is "Date" or "DateTime";
        Dictionary<string, IReadOnlyDictionary<string, string>>? messages = null;
        foreach (var (rule, row) in Messages)
            if (row.ToModel() is { } texts) (messages ??= new(StringComparer.Ordinal))[rule] = texts;

        // A calculated value is never typed: it keeps when it shows and how it compares, nothing about typing it.
        var rules = Calculated
            ? new Engine.ValueRules(Formula, Visible.ToModel(), null, null, null, null, null, null, null, ComparisonModels(), null)
            : new Engine.ValueRules(
                null, Visible.ToModel(), Enabled.ToModel(), Required.ToModel(),
                kind is "Text" or "Url" ? Pattern : null,
                multiple ? MinItems : null, multiple ? MaxItems : null,
                date ? Earliest : null, date ? Latest : null,
                ComparisonModels(), messages);
        if (kind == "Asset" && !Calculated)
            rules = rules with
            {
                Extensions = Extensions.Split([',', ' ', ';', '\u060C'], StringSplitOptions.RemoveEmptyEntries),
                MinSize = MinSize.ToModel(), MaxSize = MaxSize.ToModel(), MinWidth = MinWidth, MinHeight = MinHeight
            };
        var normalized = Engine.RuleValidation.Normalize(rules);
        // A calculation switched on with no formula yet is still a rule: the check asks for the formula.
        if (Calculated && string.IsNullOrWhiteSpace(Formula)) normalized = (normalized ?? new Engine.ValueRules()) with { Formula = "" };
        return normalized;
    }

    private List<Engine.ValueComparison>? ComparisonModels() =>
        Comparisons.Count == 0 ? null : [.. Comparisons.Select(c => new Engine.ValueComparison(c.Op, c.Other, c.Message.ToModel()))];
}

/// <summary>A file size as it is typed: a number of KB or MB, kept by the rules in bytes.</summary>
public sealed class SizeRow
{
    public const long Kilobyte = 1024, Megabyte = 1024 * 1024;

    public decimal? Amount { get; set; }
    public long Unit { get; set; } = Kilobyte;

    internal void Load(long? bytes)
    {
        Unit = bytes is >= Megabyte ? Megabyte : Kilobyte;
        Amount = bytes is { } value ? decimal.Round((decimal)value / Unit, 4) / 1.0000m : null;
    }

    public long? ToModel() => Amount is { } amount
        ? (long)Math.Round(Math.Clamp(amount, -1_000_000_000m, 1_000_000_000m) * Unit, MidpointRounding.AwayFromZero)
        : null;
}

/// <summary>A condition as it is edited: off (the rule is not set), or all or any of its tests.</summary>
public sealed class ConditionRow
{
    public bool On { get; private set; }
    public Engine.ConditionMatch Match { get; set; } = Engine.ConditionMatch.All;
    public List<TestRow> Tests { get; } = [];

    /// <summary>Turns the rule on (with a first, empty test to fill in) or off.</summary>
    public void Set(bool on)
    {
        On = on;
        if (on && Tests.Count == 0) Tests.Add(new TestRow());
    }

    internal void Load(Engine.ValueCondition? condition)
    {
        Tests.Clear();
        On = condition is not null;
        if (condition is null) return;
        Match = condition.Match;
        Tests.AddRange((condition.Tests ?? []).Select(t => new TestRow { Key = t.Key, Op = t.Op, To = [.. t.To ?? []] }));
    }

    internal Engine.ValueCondition? ToModel() => On
        ? new Engine.ValueCondition([.. Tests.Select(t => new Engine.ValueTest(t.Key, t.Op, t.TakesOperand ? [.. t.To] : null))], Match)
        : null;
}

/// <summary>One test of a condition as it is edited: the value it looks at, the question, and what it compares with.</summary>
public sealed class TestRow
{
    public string Key { get; set; } = "";
    public Engine.TestOperator Op { get; set; } = Engine.TestOperator.IsSet;
    public List<string> To { get; set; } = [];

    public bool TakesOperand => Op is not (Engine.TestOperator.IsSet or Engine.TestOperator.IsEmpty);

    /// <summary>The single operand, for the questions that compare with one thing.</summary>
    public string Operand
    {
        get => To.Count > 0 ? To[0] : "";
        set => To = string.IsNullOrEmpty(value) ? [] : [value];
    }

    /// <summary>Looks at another value: the question and the operand start over, with what fits that value's kind.</summary>
    public void LookAt(string key, string kind, bool multiple)
    {
        Key = key;
        Op = Engine.RuleValidation.OperatorsFor(kind, multiple)[0];
        To = kind == "Boolean" ? ["true"] : [];
    }

    public void Ask(Engine.TestOperator op)
    {
        var single = op is Engine.TestOperator.GreaterThan or Engine.TestOperator.AtLeast or Engine.TestOperator.LessThan or Engine.TestOperator.AtMost or Engine.TestOperator.Contains;
        Op = op;
        if (!TakesOperand) To = [];
        else if (single && To.Count > 1) To = [To[0]];
    }

    public void Toggle(string option, bool on)
    {
        if (on) { if (!To.Contains(option)) To.Add(option); }
        else To.Remove(option);
    }
}

/// <summary>One comparison with another value as it is edited.</summary>
public sealed class ComparisonRow
{
    public Engine.ComparisonOperator Op { get; set; } = Engine.ComparisonOperator.GreaterThan;
    public string Other { get; set; } = "";
    public MessageRow Message { get; set; } = new();
}

/// <summary>A message in the field's own words, in English and Arabic; other languages it came with are kept.</summary>
public sealed class MessageRow
{
    public string En { get; set; } = "";
    public string Ar { get; set; } = "";
    private Dictionary<string, string> Others { get; } = new(StringComparer.Ordinal);

    public bool IsEmpty => string.IsNullOrWhiteSpace(En) && string.IsNullOrWhiteSpace(Ar) && Others.Count == 0;

    public static MessageRow From(IReadOnlyDictionary<string, string>? texts)
    {
        var row = new MessageRow();
        foreach (var (language, text) in texts ?? new Dictionary<string, string>())
            switch (language)
            {
                case "en": row.En = text; break;
                case "ar": row.Ar = text; break;
                default: row.Others[language] = text; break;
            }
        return row;
    }

    public IReadOnlyDictionary<string, string>? ToModel()
    {
        if (IsEmpty) return null;
        var texts = new Dictionary<string, string>(Others, StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(En)) texts["en"] = En.Trim();
        if (!string.IsNullOrWhiteSpace(Ar)) texts["ar"] = Ar.Trim();
        return texts;
    }
}
