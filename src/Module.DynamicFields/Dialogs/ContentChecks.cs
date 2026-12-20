using System.Globalization;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// One problem the browser found in a value before asking the server: the owner path (<c>/content/{key}</c>) and the
/// message as an English template with its arguments (the keys of <c>i18n/ar.json</c>), localized by the caller with
/// <c>L[Text, Args]</c>.
/// </summary>
public sealed record ContentCheck(string Path, string Text, params object[] Args)
{
    /// <summary>The server's code for the same problem, when a field can have its own words for it.</summary>
    public string? Code { get; init; }
}

/// <summary>
/// The checks the editor and the builder's preview run in the browser before saving (DynamicFields v2 P4): required,
/// lengths, number ranges and whole numbers, dates, web addresses, choices, ids, the most a lookup takes, the files an
/// Asset value takes (<c>accept</c>, when the picked file's type or name is known), and the values' own rules
/// (<see cref="RuleChecks"/>: required while something holds, patterns, comparisons with another value; a value the
/// rules hide or lock is not checked, a calculated one is checked as calculated). They mirror the server's legacy rules
/// (<c>ContentTreeValidator</c>) with the same English texts, so a problem reads the same whichever side finds it, but
/// they only save a round trip: the server's check (legacy, schema or compare engine) still decides, and its issues are
/// shown beside the values in the same way. Pure: no services, so tests run it directly.
/// </summary>
public static class ContentChecks
{
    /// <summary>The longest id (a file, keyword, term or user id), as the server's rules.</summary>
    public const int MaxIdLength = 128;

    /// <summary>
    /// The problems of the values (with a group, only that group's), at most one per value, in the field's order. Values
    /// left empty are only checked for being required.
    /// </summary>
    public static IReadOnlyList<ContentCheck> Run(ContentEditorState state, string? group = null)
    {
        var found = new List<ContentCheck>();
        var logic = state.HasRules ? state.Logic() : null;
        var findings = logic is null ? [] : RuleChecks.Check(logic, state.FactsOf);
        foreach (var value in state.Values)
        {
            var key = value.Property.Key;
            if (!state.InGroup(key, group) || logic?.IsActive(key) == false) continue;
            // A calculated value is checked as it is calculated now, whatever was stored for it.
            var shown = logic?.IsCalculated(key) == true ? new ContentEditorState.ValueState(value.Property, logic.Get(key)) : value;
            // MD2: an empty caption, alt or credit that Media supplies for the file is not missing.
            if (!shown.HasValue && state.SatisfiedByMedia(value)) continue;
            var problem = Check(shown, state.Files);
            if (logic is null)
            {
                if (problem is not null) found.Add(problem);
                continue;
            }
            var rules = logic.Values.First(v => v.Key == key);
            if (problem is not null) found.Add(InTheFieldsWords(problem, rules));
            else if (findings.FirstOrDefault(f => f.Key == key && f.Code != RuleCodes.Required) is { } finding)
                found.Add(Of(finding, rules));
        }
        return found;
    }

    /// <summary>A problem a rule found, as a check: in the field's own words when it has them, else the standard message.</summary>
    public static ContentCheck Of(RuleFinding finding, LogicValue value)
    {
        var at = $"/content/{finding.Key}";
        var culture = CultureInfo.CurrentUICulture;
        if ((RuleMessages.Of(finding.Message, finding.Args, culture) ?? RuleMessages.For(value, finding.Code, finding.Args, culture)) is { } own)
            return new(at, AsTemplate(own)) { Code = finding.Code };
        var text = RuleCodes.Texts[finding.Code].Replace("{label}", "{0}", StringComparison.Ordinal);
        foreach (var name in new[] { "min", "max", "other", "extensions" })
            if (finding.Args.TryGetValue(name, out var argument))
                return new(at, text.Replace("{" + name + "}", "{1}", StringComparison.Ordinal), value.Label, argument) { Code = finding.Code };
        return new(at, text, value.Label) { Code = finding.Code };
    }

    /// <summary>A kind's problem, told in the field's own words when the field has them for it.</summary>
    private static ContentCheck InTheFieldsWords(ContentCheck problem, LogicValue value)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["label"] = value.Label };
        if (problem.Args.Length > 1)
        {
            var argument = Convert.ToString(problem.Args[1], CultureInfo.InvariantCulture) ?? "";
            args[problem.Code is "min-length" or "minimum" ? "min" : "max"] = argument;
        }
        return RuleMessages.For(value, problem.Code, args, CultureInfo.CurrentUICulture) is { } own
            ? new(problem.Path, AsTemplate(own)) { Code = problem.Code }
            : problem;
    }

    /// <summary>A message as a template that formats to itself: callers localize and format a check's text.</summary>
    private static string AsTemplate(string message) => message.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    /// <summary>The first problem of one value, or null.</summary>
    public static ContentCheck? Check(ContentEditorState.ValueState value, IReadOnlyDictionary<string, PickedFile>? files = null)
    {
        var p = value.Property;
        var at = $"/content/{p.Key}";
        if (!value.HasValue)
            return value.Required ? new(at, "{0} is required.", p.Label) { Code = "required" } : null;

        if (value.IsLookup)
            return value.Multiple && value.Lookup?.MaxSelections is { } most && value.Picks.Count > most
                ? new(at, "{0} has at most {1} values.", p.Label, most) { Code = "too-many-values" }
                : null;
        if (p.Kind == PropertyKind.Boolean && !value.Multiple) return null;

        var items = value.Multiple ? value.Items.Where(i => i.Trim().Length > 0).ToList() : [value.Text];
        foreach (var item in items)
            if (Item(p, item, at, files) is { } problem) return problem;
        return null;
    }

    private static ContentCheck? Item(FieldProperty p, string raw, string at, IReadOnlyDictionary<string, PickedFile>? files)
    {
        var text = p.Kind == PropertyKind.RichText ? raw : raw.Trim();
        // MD3: a withdrawn file's placeholder is not an id to check; it is saved back until it is replaced.
        if (p.Kind == PropertyKind.Asset && WithdrawnAsset.FromText(text) is not null) return null;
        switch (p.Kind)
        {
            case PropertyKind.Text or PropertyKind.RichText:
                if (p.MinLength is { } min && text.Length < min) return new(at, "{0} has at least {1} characters.", p.Label, min) { Code = "min-length" };
                if (p.MaxLength is { } max && text.Length > max) return new(at, "{0} has at most {1} characters.", p.Label, max) { Code = "max-length" };
                return null;
            case PropertyKind.Integer or PropertyKind.Decimal:
                if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
                    || (p.Kind == PropertyKind.Integer && number != decimal.Truncate(number)))
                    return new(at, p.Kind == PropertyKind.Integer ? "{0} is a whole number." : "{0} is a number.", p.Label);
                if (p.Minimum is { } low && number < (decimal)low) return new(at, "{0} is at least {1}.", p.Label, Number(low)) { Code = "minimum" };
                if (p.Maximum is { } high && number > (decimal)high) return new(at, "{0} is at most {1}.", p.Label, Number(high)) { Code = "maximum" };
                return null;
            case PropertyKind.Date:
                return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                    ? null : new(at, "{0} is a date, yyyy-MM-dd.", p.Label);
            case PropertyKind.DateTime:
                return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out _)
                    ? null : new(at, "{0} is a date and time.", p.Label);
            case PropertyKind.Url:
                return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                    ? null : new(at, "{0} is an http or https address.", p.Label);
            case PropertyKind.Embed:
                // The shape here; the provider and the tenant's list are the server's (its iframe hosts are not known here).
                return text.Length <= 2048 && Uri.TryCreate(text, UriKind.Absolute, out var embed) && embed.Scheme == "https"
                    ? null : new(at, "{0} is the https address of a post or a video.", p.Label);
            case PropertyKind.Choice:
                return p.Options?.Contains(text) == true ? null : new(at, "{0} is one of: {1}.", p.Label, string.Join(", ", p.Options ?? []));
            case PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term or PropertyKind.User:
                if (text.Length > MaxIdLength) return new(at, "{0} is an id of 1 to {1} characters.", p.Label, MaxIdLength);
                if (p.Kind == PropertyKind.Asset && p.Accept is { Count: > 0 } accept && files?.GetValueOrDefault(text) is { } file
                    && !Accepts(accept, file))
                    return new(at, "{0} takes only {1}; {2} is not one of them.", p.Label, string.Join(", ", accept), file.Name);
                return null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Whether a file matches an accept list, as a browser's file input reads one: a content type (<c>image/png</c>), a
    /// family (<c>image/*</c>) or an extension (<c>.pdf</c>), ignoring case. A file whose type and name say nothing
    /// (neither is known) is let through: the server and Storage decide.
    /// </summary>
    public static bool Accepts(IEnumerable<string> accept, PickedFile file)
    {
        var type = file.ContentType?.Trim().ToLowerInvariant();
        var name = file.Name?.Trim().ToLowerInvariant() ?? "";
        var extension = Path.GetExtension(name);
        if (string.IsNullOrEmpty(type) && string.IsNullOrEmpty(extension)) return true;
        foreach (var entry in accept)
        {
            var a = entry.Trim().ToLowerInvariant();
            if (a.Length == 0) continue;
            if (a.StartsWith('.') && extension == a) return true;
            if (type is null) continue;
            if (a.EndsWith("/*", StringComparison.Ordinal) && type.StartsWith(a[..^1], StringComparison.Ordinal)) return true;
            if (a == type) return true;
        }
        return false;
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
}
