using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// What stops a node from being saved, as an editor shows it: issues beside the values the form mode shows, and the
/// others (values the mode leaves out, the style when it is hidden, issues of no single value) listed below the form.
/// The edit-content dialog and the studio's node editor panel check the same way: required values first, without a
/// round trip (ContentChecks), then the server's check (<c>validate-node</c>), which is the one that counts.
/// </summary>
public sealed class NodeChecks
{
    private readonly ContentEditorState _state;
    private readonly FormModeView.Layout _layout;
    private readonly string? _group;
    private readonly IStringLocalizer _l;

    public NodeChecks(ContentEditorState state, string mode, string? group, IStringLocalizer l)
    {
        _state = state;
        _group = group;
        _l = l;
        _layout = FormModeView.For(state.Field, mode, group);
    }

    /// <summary>Issues by owner path (/content/{key}, /style/{key}) for the values the form shows.</summary>
    public Dictionary<string, string> Issues { get; } = [];

    /// <summary>Issues the form cannot show beside a value.</summary>
    public List<string> Other { get; } = [];

    /// <summary>Whether a style issue was found (the style section should open).</summary>
    public bool StyleIssue { get; private set; }

    public bool Ok => Issues.Count == 0 && Other.Count == 0;

    /// <summary>
    /// The browser's checks (<see cref="ContentChecks"/>, P4): required values, lengths, ranges, whole numbers, dates,
    /// web addresses, choices, ids, the most a lookup takes and the files an Asset value accepts, in the user's language.
    /// </summary>
    public NodeChecks Required()
    {
        foreach (var check in _state.Checks(_group)) Report(check.Path, _l[check.Text, check.Args]);
        return this;
    }

    /// <summary>
    /// The server's answer. With a group, the other groups' values are someone else's to fix: only this group's issues
    /// (and the style's) count.
    /// </summary>
    public NodeChecks Server(ContentReport report)
    {
        foreach (var issue in report.Issues.Where(i => _group is null || OwnerKey(i.Path) is not { } key || _state.InGroup(key, _group)))
        {
            var at = _state.OwnerPath(issue.Path);
            if (at is null) Other.Add($"{issue.Path}: {issue.Message}");
            else Report(at, issue.Message);
            if (issue.Path.StartsWith("/style", StringComparison.Ordinal)) StyleIssue = true;
        }
        return this;
    }

    /// <summary>
    /// An issue at an owner path: beside its value when this form mode shows it, else below the form with the value's
    /// label (the mode switcher, or "Show the whole form", brings it into view).
    /// </summary>
    public void Report(string path, string message)
    {
        if (OwnerKey(path) is { } key && !_layout.Shows(key))
        {
            var label = _state.Field.Properties.FirstOrDefault(p => p.Key == key)?.Label ?? key;
            Other.Add(_l["{0} (not in this form): {1}", label, message]);
        }
        else if (!_layout.Style && path.StartsWith("/style", StringComparison.Ordinal))
            Other.Add(_l["Style (not in this form): {0}", message]);
        else Issues.TryAdd(path, message);
    }

    /// <summary>The value key an issue's path is under (/content/topics/1 → topics), or null for a style or other issue.</summary>
    public static string? OwnerKey(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "content" ? parts[1].Replace("~1", "/").Replace("~0", "~") : null;
    }
}
