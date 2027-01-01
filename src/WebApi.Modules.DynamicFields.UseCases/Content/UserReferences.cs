using System.Text.Json;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;

/// <summary>
/// The member check of User values, beside the lookup check: every user id of the content is asked of the identity
/// service at once (<see cref="IUserNames"/>, as the caller, at most <see cref="IUserNames.MaxIds"/> ids a request). An id
/// that is not a member of the tenant (unknown, removed, only invited) is an issue at that value; a suspended member who
/// had joined still counts. When the identity service cannot answer, or the caller is not an active member, every User
/// value is an issue: content is never accepted unchecked (as with lookups). Content without User values asks nothing.
/// </summary>
public static class UserReferences
{
    private sealed record Reference(string At, FieldProperty Property, string UserId);

    public static async Task CheckAsync(IEnumerable<(ContentNode Node, FieldSnapshot Field, string At)> nodes, IUserNames users,
        List<ContentIssue> issues, CancellationToken ct)
    {
        var references = new List<Reference>();
        foreach (var (node, field, at) in nodes) Collect(node.Content, field, $"{at}/content", references);
        if (references.Count == 0) return;

        var members = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var chunk in references.Select(r => r.UserId).Distinct(StringComparer.Ordinal).Chunk(IUserNames.MaxIds))
                foreach (var name in await users.ResolveAsync(chunk, ct))
                    members.Add(name.UserId);
        }
        catch (Exception e) when (e is UserNamesUnavailableException or UnauthorizedAccessException or ArgumentException or HttpRequestException)
        {
            foreach (var r in references) issues.Add(IssueCodes.UsersUnavailable.At(r.At, ("label", r.Property.Label), ("reason", e.Message)));
            return;
        }

        foreach (var r in references)
            if (!members.Contains(r.UserId))
                issues.Add(IssueCodes.UserNotMember.At(r.At, ("label", r.Property.Label), ("user", r.UserId)));
    }

    /// <summary>The user ids of one node's content; malformed ones are left to the shape check.</summary>
    private static void Collect(JsonElement content, FieldSnapshot field, string at, List<Reference> references)
    {
        if (content.ValueKind != JsonValueKind.Object) return;
        foreach (var p in field.Properties)
        {
            if (p.Kind != PropertyKind.User) continue;
            if (!content.TryGetProperty(p.Key, out var value) || value.ValueKind == JsonValueKind.Null) continue;

            if (p.Multiple)
            {
                if (value.ValueKind != JsonValueKind.Array) continue;
                var i = 0;
                foreach (var element in value.EnumerateArray()) Add(element, $"{at}/{Escape(p.Key)}/{i++}");
            }
            else Add(value, $"{at}/{Escape(p.Key)}");

            void Add(JsonElement element, string where)
            {
                if (element.ValueKind == JsonValueKind.String && element.GetString() is { Length: > 0 and <= ContentTreeValidator.MaxIdLength } id
                    && id.Trim().Length > 0)
                    references.Add(new(where, p, id));
            }
        }
    }

    private static string Escape(string key) => key.Replace("~", "~0").Replace("/", "~1");
}
