namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// The platform's two special-case upgrades written as migration specs (proposal #22), so they run through
/// <see cref="FieldMigration"/> like any other.
/// </summary>
public static class WellKnownMigrations
{
    /// <summary>The field key of the body a post kind holds (<c>block.body</c>).</summary>
    public const string BodyField = "block.body";

    /// <summary>The node id the body gets (another one when the post already uses it: <c>body-2</c>…).</summary>
    public const string BodyNodeId = "body";

    /// <summary>The schema id (and its only version, 1) of a post made from a title and a body only, before it had a kind.</summary>
    public const string LegacyRootField = "legacy.basic";

    /// <summary>
    /// DynamicFields' body upgrade (<c>POST /catalog/starter-fields/body-upgrade</c>): a starter post kind's new version
    /// holds one <c>block.body</c> (at <paramref name="bodyVersion"/>), and the blocks that sat at its top
    /// (<paramref name="wrapped"/>, the body's contents the old version allowed) move into it, in their order. The values
    /// do not change. The version it is published with carries this spec.
    /// </summary>
    public static FieldMigrationSpec Body(int fromVersion, IEnumerable<string> wrapped, int bodyVersion) =>
        new(fromVersion, [new MigrationOp(MigrationOps.Wrap, Fields: [.. wrapped.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            Field: BodyField, Version: bodyVersion, NodeId: BodyNodeId)]);

    /// <summary>
    /// The legacy root fill: a post made from a title and a body (<see cref="LegacyRootField"/>, content
    /// <c>{ title, body }</c>) gets its kind's root values: the title becomes the headline (<paramref name="hasHeadline"/>;
    /// otherwise it is dropped, as it stays the post's title), and the body is dropped from the root, as it stays the
    /// post's plain body. <see cref="FieldMigration.MigratedKey"/> of <c>title</c> says where its translation goes.
    /// </summary>
    public static FieldMigrationSpec LegacyRoot(bool hasHeadline = true) =>
        new(1, [
            hasHeadline ? new MigrationOp(MigrationOps.Rename, From: "title", To: "headline") : new MigrationOp(MigrationOps.Drop, From: "title"),
            new MigrationOp(MigrationOps.Drop, From: "body")
        ]);

    /// <summary>An empty spec: the values move to the next version as they are.</summary>
    public static FieldMigrationSpec AsIs(int fromVersion) => new(fromVersion, []);
}
