using System.Collections;
using System.Globalization;
using System.Reflection;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

/// <summary>
/// One kind of content problem: a stable <see cref="Code"/> (what a client switches on, never translated) and its
/// English <see cref="Text"/>, with <c>{name}</c> placeholders for the <see cref="ContentIssue.Args"/>. The Arabic text is
/// in <c>i18n/ar.json</c> under the English one, as every server text of the module (<see cref="Texts"/>).
/// </summary>
public sealed record IssueCode(string Code, string Text)
{
    /// <summary>This problem at <paramref name="path"/>, its message in the request's language.</summary>
    public ContentIssue At(string path, params (string Name, object? Value)[] args)
    {
        var values = new Dictionary<string, string>(args.Length, StringComparer.Ordinal);
        foreach (var (name, value) in args) values[name] = IssueCodes.Format(value);
        return new ContentIssue(path, IssueCodes.Message(this, values), Code, values);
    }
}

/// <summary>
/// Every code a content issue (<c>POST /content/validate</c>, <c>/content/validate-node</c>, translations, JSON-LD's
/// skipped nodes) can carry, in one place. The list with both texts is <c>docs/issue-codes.md</c>; a unit test keeps the
/// two, and the Arabic of every code, in step. A code is never renamed or reused: add a new one.
/// </summary>
public static class IssueCodes
{
    // The tree
    public static readonly IssueCode TooManyNodes = new("too-many-nodes", "A post has at most {max} nodes.");
    public static readonly IssueCode TooDeep = new("too-deep", "Content nests at most {max} levels.");
    public static readonly IssueCode FieldNotPublished = new("field-not-published", "Field '{field}' version {version} is not published.");
    public static readonly IssueCode NotRoot = new("not-root", "Field '{field}' cannot be a post's root.");
    public static readonly IssueCode ChildNotAllowed = new("child-not-allowed", "'{parent}' cannot contain '{field}'.");
    public static readonly IssueCode ChildVersion = new("child-version", "'{parent}' version {parentVersion} contains '{field}' version {pinned}, not {version}.");
    public static readonly IssueCode TooFewChildren = new("too-few-children", "'{field}' needs at least {min} '{child}' (has {count}).");
    public static readonly IssueCode TooManyChildren = new("too-many-children", "'{field}' holds at most {max} '{child}' (has {count}).");
    public static readonly IssueCode ChildMissing = new("child-missing", "A child node is missing.");
    public static readonly IssueCode NodeIdInvalid = new("node-id-invalid", "A node id is 1 to {max} characters, without spaces around it.");
    public static readonly IssueCode NodeIdReserved = new("node-id-reserved", "'{id}' is the root's key in overlays, not a node id.");
    public static readonly IssueCode NodeIdTwice = new("node-id-twice", "Node id '{id}' is used twice (also at '{other}').");
    public static readonly IssueCode NodeIdTwiceRoot = new("node-id-twice-root", "Node id '{id}' is used twice (also at the root).");

    // A node's values
    public static readonly IssueCode ContentNotObject = new("content-not-object", "Content is a JSON object.");
    public static readonly IssueCode UnknownValue = new("unknown-value", "'{field}' has no value '{name}'.");
    public static readonly IssueCode Required = new("required", "{label} is required.");
    public static readonly IssueCode NotList = new("not-list", "{label} is a list.");
    public static readonly IssueCode ListEmpty = new("list-empty", "{label} needs at least one value.");
    public static readonly IssueCode TooManyValues = new("too-many-values", "{label} has at most {max} values.");
    public static readonly IssueCode NotText = new("not-text", "{label} is text.");
    public static readonly IssueCode MinLength = new("min-length", "{label} has at least {min} characters.");
    public static readonly IssueCode MaxLength = new("max-length", "{label} has at most {max} characters.");
    public static readonly IssueCode NotInteger = new("not-integer", "{label} is a whole number.");
    public static readonly IssueCode NotNumber = new("not-number", "{label} is a number.");
    public static readonly IssueCode Minimum = new("minimum", "{label} is at least {min}.");
    public static readonly IssueCode Maximum = new("maximum", "{label} is at most {max}.");
    public static readonly IssueCode NotBoolean = new("not-boolean", "{label} is true or false.");
    public static readonly IssueCode NotDate = new("not-date", "{label} is a date, yyyy-MM-dd.");
    public static readonly IssueCode NotDateTime = new("not-date-time", "{label} is a date and time with its offset (ISO 8601, e.g. 2026-11-21T09:30:00+02:00).");
    public static readonly IssueCode NotUrl = new("not-url", "{label} is an http or https address.");
    public static readonly IssueCode NotOption = new("not-option", "{label} is one of: {options}.");
    public static readonly IssueCode NotId = new("not-id", "{label} is an id of 1 to {max} characters.");
    public static readonly IssueCode NotUserId = new("not-user-id", "{label} is a user id of 1 to {max} characters.");

    // A value's rules (ValueRules): its pattern, its number of items, its days, and how it compares with another value
    public static readonly IssueCode Pattern = Rule(RuleCodes.Pattern);
    public static readonly IssueCode MinItems = Rule(RuleCodes.MinItems);
    public static readonly IssueCode MaxItems = Rule(RuleCodes.MaxItems);
    public static readonly IssueCode Earliest = Rule(RuleCodes.Earliest);
    public static readonly IssueCode Latest = Rule(RuleCodes.Latest);
    public static readonly IssueCode FileType = Rule(RuleCodes.FileType);
    public static readonly IssueCode FileTooSmall = Rule(RuleCodes.FileTooSmall);
    public static readonly IssueCode FileTooLarge = Rule(RuleCodes.FileTooLarge);
    public static readonly IssueCode ImageTooNarrow = Rule(RuleCodes.ImageTooNarrow);
    public static readonly IssueCode ImageTooShort = Rule(RuleCodes.ImageTooShort);
    public static readonly IssueCode After = Rule(RuleCodes.After);
    public static readonly IssueCode OnOrAfter = Rule(RuleCodes.OnOrAfter);
    public static readonly IssueCode Before = Rule(RuleCodes.Before);
    public static readonly IssueCode OnOrBefore = Rule(RuleCodes.OnOrBefore);
    public static readonly IssueCode GreaterThan = Rule(RuleCodes.GreaterThan);
    public static readonly IssueCode AtLeast = Rule(RuleCodes.AtLeast);
    public static readonly IssueCode LessThan = Rule(RuleCodes.LessThan);
    public static readonly IssueCode AtMost = Rule(RuleCodes.AtMost);
    public static readonly IssueCode SameAs = Rule(RuleCodes.SameAs);
    public static readonly IssueCode DifferentFrom = Rule(RuleCodes.DifferentFrom);

    /// <summary>A rule's issue code, with the text the editor in the browser shows for it (<see cref="RuleCodes"/>).</summary>
    private static IssueCode Rule(string code) => new(code, RuleCodes.Texts[code]);

    // Lookup values: the shape, then the owner's answer
    public static readonly IssueCode LookupNotItem = new("lookup-not-item", "{label} is an item of a list: { \"key\": …, \"text\": … }.");
    public static readonly IssueCode LookupUnknownMember = new("lookup-unknown-member", "{label} has no '{name}'.");
    public static readonly IssueCode LookupPathTooLong = new("lookup-path-too-long", "{label}'s path is a list of at most {max} items above it.");
    public static readonly IssueCode LookupPathItem = new("lookup-path-item", "{label}'s path holds items { key, text }.");
    public static readonly IssueCode LookupKey = new("lookup-key", "{label}: the key is text of 1 to {max} characters.");
    public static readonly IssueCode LookupText = new("lookup-text", "{label}: the text is at most {max} characters.");
    public static readonly IssueCode LookupUnavailable = new("lookup-unavailable", "{label}: the list could not be checked. {reason}");
    public static readonly IssueCode LookupNotInList = new("lookup-not-in-list", "{label}: '{key}' is not in the list.");
    public static readonly IssueCode LookupNotInFieldList = new("lookup-not-in-field-list", "{label}: '{key}' is not in the list for this field.");
    public static readonly IssueCode LookupParentFirst = new("lookup-parent-first", "{label}: choose the value of '{parent}' first.");
    public static readonly IssueCode LookupWrongParent = new("lookup-wrong-parent", "{label}: '{text}' does not belong to the value chosen above it.");
    public static readonly IssueCode LookupTooDeep = new("lookup-too-deep", "{label} goes at most {max} levels deep.");
    public static readonly IssueCode LookupNotUnderRoot = new("lookup-not-under-root", "{label}: '{text}' is not under the field's starting item.");
    public static readonly IssueCode LookupNotUnderParent = new("lookup-not-under-parent", "{label}: '{text}' is not under the item above it.");
    public static readonly IssueCode LookupNotLeaf = new("lookup-not-leaf", "{label}: choose a more specific item than '{text}'.");

    // Term values of a property with a vocabulary (a Taxonomies scheme): Taxonomies' answer
    public static readonly IssueCode TermsUnavailable = new("terms-unavailable", "{label}: the terms could not be checked. {reason}");
    public static readonly IssueCode TermNotInVocabulary = new("term-not-in-vocabulary", "{label}: '{term}' is not a term of the vocabulary '{vocabulary}'.");

    // User values
    public static readonly IssueCode UsersUnavailable = new("users-unavailable", "{label}: the people could not be checked. {reason}");
    public static readonly IssueCode UserNotMember = new("user-not-member", "{label}: '{user}' is not a member of this tenant.");

    // Post references: the shape is a lookup item's (above), then Content's answer
    public static readonly IssueCode ReferenceUnavailable = new("reference-unavailable", "{label}: the posts could not be checked. {reason}");
    public static readonly IssueCode ReferenceNotFound = new("reference-not-found", "{label}: '{key}' is not a published post.");
    public static readonly IssueCode ReferenceNotOfKind = new("reference-not-of-kind", "{label}: '{key}' is not a published post of the kinds it takes: {kinds}.");

    // Embeds: the shape in both engines, then the providers (the field's and the tenant's)
    public static readonly IssueCode NotEmbed = new("not-embed", "{label} is the https address of a post or a video, at most {max} characters.");
    public static readonly IssueCode EmbedUnknown = new("embed-unknown", "{label}: '{url}' is not the address of a post or a video the embeds know (a tweet, a YouTube video, an Instagram post, a Facebook video).");
    public static readonly IssueCode EmbedNotInField = new("embed-not-in-field", "{label} takes only {providers}; '{url}' is from {provider}.");
    public static readonly IssueCode EmbedNotAllowed = new("embed-not-allowed", "{label}: this site does not allow embeds from {provider}.");

    // Withdrawn files (MD3)
    public static readonly IssueCode Withdrawn = new("withdrawn", "{label}: the file was withdrawn. Replace it before publishing.");
    public static readonly IssueCode WithdrawnUnknownMember = new("withdrawn-unknown-member", "{label} (withdrawn) has no '{name}'.");
    public static readonly IssueCode WithdrawnNotObject = new("withdrawn-not-object", "{label} (withdrawn): 'withdrawn' is { reason, at }.");
    public static readonly IssueCode WithdrawnReason = new("withdrawn-reason", "{label} (withdrawn): the reason is one of: {reasons}.");
    public static readonly IssueCode WithdrawnAt = new("withdrawn-at", "{label} (withdrawn): 'at' is a date and time (ISO 8601).");
    public static readonly IssueCode WithdrawnItemId = new("withdrawn-item-id", "{label} (withdrawn): 'itemId' is an id of 1 to {max} characters.");
    public static readonly IssueCode WithdrawnMediaId = new("withdrawn-media-id", "{label} (withdrawn): 'mediaId' is an id of 1 to {max} characters, or null.");
    public static readonly IssueCode WithdrawnSize = new("withdrawn-size", "{label} (withdrawn): '{name}' is a whole number of pixels, 1 to {max}.");
    public static readonly IssueCode WithdrawnBothSizes = new("withdrawn-both-sizes", "{label} (withdrawn): give both 'width' and 'height', or neither.");

    // Style
    public static readonly IssueCode StyleNotObject = new("style-not-object", "Style is a JSON object.");
    public static readonly IssueCode UnknownStyle = new("unknown-style", "'{field}' has no style '{name}'.");
    public static readonly IssueCode Breakpoints = new("breakpoints", "Breakpoints are {breakpoints}.");
    public static readonly IssueCode StyleToken = new("style-token", "{label} is one of: {values}.");
    public static readonly IssueCode StyleTokenResponsive = new("style-token-responsive", "{label} is one of: {values}, or one per breakpoint.");

    // Translation overlays
    public static readonly IssueCode TranslationLanguage = new("translation-language", "The language is a BCP 47 tag such as ar, en or en-GB.");
    public static readonly IssueCode TranslationNoNode = new("translation-no-node", "The content has no node '{id}'.");
    public static readonly IssueCode NotTranslated = new("not-translated", "{label} is not translated.");
    public static readonly IssueCode TranslationMissing = new("translation-missing", "The translation of {label} is missing: leave the key out instead.");
    public static readonly IssueCode TranslationHash = new("translation-hash", "The translation of {label} needs the hash of its source value.");
    public static readonly IssueCode TranslationNotList = new("translation-not-list", "{label} is a list of texts.");
    public static readonly IssueCode TranslationEmpty = new("translation-empty", "The translation of {label} is empty: leave it out instead.");

    // Field-version migrations (proposal #22): the spec's check (/fields/{key}/migration/check, publish) and what applying it warns
    public static readonly IssueCode MigrationFromVersion = new("migration-from-version", "The migration is written from version {from}, but it must start from version {expected}.");
    public static readonly IssueCode MigrationFirstVersion = new("migration-first-version", "A field's first version has nothing to migrate from: remove the migration.");
    public static readonly IssueCode MigrationOpUnknown = new("migration-op-unknown", "'{op}' is not an operation; use one of: {ops}.");
    public static readonly IssueCode MigrationNeeds = new("migration-needs", "{op} needs {member}.");
    public static readonly IssueCode MigrationPathInvalid = new("migration-path-invalid", "'{path}' is not a value path: keys joined by '/'.");
    public static readonly IssueCode MigrationScopeInvalid = new("migration-scope-invalid", "The scope is content or style, not '{scope}'.");
    public static readonly IssueCode MigrationNoValue = new("migration-no-value", "There is no value '{key}' at this step: version {version} has none, or an earlier operation moved it.");
    public static readonly IssueCode MigrationNotInNew = new("migration-not-in-new", "The new version has no value '{key}'.");
    public static readonly IssueCode MigrationSamePath = new("migration-same-path", "'{path}' is moved onto itself.");
    public static readonly IssueCode MigrationRenameParent = new("migration-rename-parent", "A rename keeps the value where it is, so '{from}' and '{to}' need the same parent; use move.");
    public static readonly IssueCode MigrationTargetTwice = new("migration-target-twice", "'{path}' is written twice (also by operation {other}).");
    public static readonly IssueCode MigrationTargetKept = new("migration-target-kept", "'{key}' still holds its own value: drop or move it before writing to it.");
    public static readonly IssueCode MigrationKindUnknown = new("migration-kind-unknown", "convert takes one of: {kinds}; not '{kind}'.");
    public static readonly IssueCode MigrationDefaultKind = new("migration-default-kind", "The default of {label} is not a {kind} value.");
    public static readonly IssueCode MigrationNeedsDefault = new("migration-needs-default", "{label} is required in the new version and nothing fills it: add a setDefault.");
    public static readonly IssueCode MigrationMayBeMissing = new("migration-may-be-missing", "{label} is required, but '{key}' it comes from is optional: add a setDefault after it.");
    public static readonly IssueCode MigrationLeftOver = new("migration-left-over", "'{key}' is not in the new version: drop it or move it.");
    public static readonly IssueCode MigrationChildOld = new("migration-child-old", "Version {version} cannot contain '{field}'.");
    public static readonly IssueCode MigrationChildNew = new("migration-child-new", "The new version cannot contain '{field}'.");
    public static readonly IssueCode MigrationTargetTaken = new(MigrationWarnings.TargetTaken, MigrationWarnings.TargetTakenText);
    public static readonly IssueCode MigrationNotObject = new(MigrationWarnings.NotObject, MigrationWarnings.NotObjectText);
    public static readonly IssueCode MigrationNotSplittable = new(MigrationWarnings.NotSplittable, MigrationWarnings.NotSplittableText);
    public static readonly IssueCode MigrationSplitExtra = new(MigrationWarnings.SplitExtra, MigrationWarnings.SplitExtraText);
    public static readonly IssueCode MigrationNotConvertible = new(MigrationWarnings.NotConvertible, MigrationWarnings.NotConvertibleText);
    public static readonly IssueCode MigrationListCut = new(MigrationWarnings.ListCut, MigrationWarnings.ListCutText);

    /// <summary>Every code, in the order above.</summary>
    public static IReadOnlyList<IssueCode> All { get; } =
        [.. typeof(IssueCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(IssueCode))
            .Select(f => (IssueCode)f.GetValue(null)!)];

    private static readonly Dictionary<string, IssueCode> ByCode = All.ToDictionary(c => c.Code, StringComparer.Ordinal);

    /// <summary>The code named <paramref name="code"/>, or null.</summary>
    public static IssueCode? Find(string? code) => code is not null && ByCode.TryGetValue(code, out var found) ? found : null;

    /// <summary>
    /// The text of <paramref name="code"/> in the current UI culture (Arabic, else English), its placeholders filled from
    /// <paramref name="args"/>. A placeholder without an argument stays as it is.
    /// </summary>
    public static string Message(IssueCode code, IReadOnlyDictionary<string, string>? args) => Fill(Texts.T(code.Text), args);

    /// <summary><paramref name="template"/> with each <c>{name}</c> of <paramref name="args"/> replaced; other braces stay.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string>? args)
    {
        if (args is null || args.Count == 0) return template;
        var text = template;
        foreach (var (name, value) in args) text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);
        return text;
    }

    /// <summary>An argument as text, the same in every culture: numbers invariant, lists joined with ", ".</summary>
    public static string Format(object? value) => value switch
    {
        null => "",
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        IEnumerable list => string.Join(", ", list.Cast<object?>().Select(Format)),
        _ => value.ToString() ?? ""
    };
}
