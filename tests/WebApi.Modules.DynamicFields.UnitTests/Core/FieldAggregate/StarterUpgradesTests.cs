using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The starter update's three-way merge: base = the tenant's version 1, theirs = the starter now, ours = the tenant's
/// draft. Only additions are applied; the tenant's changes are kept; conflicts are left out and reported.
/// </summary>
public class StarterUpgradesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    /// <summary>block.section as a tenant installed it before the embed, factbox and correction blocks existed.</summary>
    private static FieldDraft OldSection =>
        StarterFields.Find("block.section")!.Draft is var d
            ? d with { Children = [.. d.Children.Where(c => c.FieldKey is not ("block.embed" or "block.factbox" or "block.correction"))] }
            : null!;

    private static FieldDraft NewSection => StarterFields.Find("block.section")!.Draft;

    /// <summary>The field's published versions, oldest first, publishing each draft in turn (children pinned to 1).</summary>
    private static FieldDefinition Published(string key, params FieldDraft[] versions)
    {
        var field = FieldDefinition.Create(key, versions[0], "admin-1", Now);
        var children = versions.SelectMany(v => v.Children).Select(c => c.FieldKey).Distinct().ToDictionary(k => k, _ => 1);
        field.Publish(children, "admin-1", Now);
        foreach (var next in versions.Skip(1))
        {
            field.EditDraft(next, Now);
            field.Publish(children, "admin-1", Now);
        }
        return field;
    }

    private static StarterMerge Merge(FieldDraft starter, FieldDefinition field) =>
        StarterUpgrades.Merge(starter, [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)], field.Draft);

    [Fact]
    public void AddsTheChildrenTheStarterAddedInTheStartersOrder()
    {
        var merge = Merge(NewSection, Published("block.section", OldSection));

        merge.HasChanges.ShouldBeTrue();
        merge.AddChildren.Select(c => c.FieldKey).ShouldBe(["block.embed", "block.factbox", "block.correction"]);
        merge.Conflicts.ShouldBeEmpty();
        merge.Draft.Children.Select(c => c.FieldKey).ShouldBe(NewSection.Children.Select(c => c.FieldKey));
        merge.Note().Children.ShouldBe(["block.embed", "block.factbox", "block.correction"]);
    }

    [Fact]
    public void KeepsTheTenantsLabelsTheirOwnValuesAndTheChildrenTheyTookOut()
    {
        var installed = OldSection;
        var heading = installed.Properties.Single(p => p.Key == "heading");
        // v2: the tenant renames the heading, adds its own value, takes the quote out and adds its own child.
        var mine = installed with
        {
            Title = "قسم",
            Properties = [heading with { Label = "العنوان", MaxLength = 120 }, .. installed.Properties.Where(p => p.Key != "heading"),
                new FieldProperty("kicker", "Kicker", PropertyKind.Text)],
            Children = [.. installed.Children.Where(c => c.FieldKey != "block.quote"), new ChildRule("block.mine")],
        };
        var field = Published("block.section", installed, mine);

        var merge = Merge(NewSection with { Properties = [.. NewSection.Properties.Select(p => p.Key == "heading" ? p with { Label = "Heading!" } : p)] }, field);

        merge.AddChildren.Select(c => c.FieldKey).ShouldBe(["block.embed", "block.factbox", "block.correction"]);
        merge.AddProperties.ShouldBeEmpty();
        merge.Draft.Title.ShouldBe("قسم");
        merge.Draft.Properties.Single(p => p.Key == "heading").Label.ShouldBe("العنوان");
        merge.Draft.Properties.Single(p => p.Key == "heading").MaxLength.ShouldBe(120);
        merge.Draft.Properties.ShouldContain(p => p.Key == "kicker");
        merge.Draft.Children.Select(c => c.FieldKey).ShouldNotContain("block.quote");
        merge.Draft.Children.Select(c => c.FieldKey).ShouldContain("block.mine");
        // The new blocks sit after the blocks that precede them in the starter, before the tenant's own child.
        var order = merge.Draft.Children.Select(c => c.FieldKey).ToList();
        order.IndexOf("block.embed").ShouldBeLessThan(order.IndexOf("block.mine"));
    }

    [Fact]
    public void LeavesOutWhatTheTenantAddedAndTookOutAgain()
    {
        var installed = OldSection;
        var withEmbed = installed with { Children = [.. installed.Children, new ChildRule("block.embed")] };
        var field = Published("block.section", installed, withEmbed, installed);

        var merge = Merge(NewSection, field);

        merge.AddChildren.Select(c => c.FieldKey).ShouldBe(["block.factbox", "block.correction"]);
        merge.Conflicts.ShouldHaveSingleItem().ShouldBe(new StarterConflict("child", "block.embed", StarterConflictCodes.RemovedByYou,
            merge.Conflicts[0].Message));
        merge.Draft.Children.Select(c => c.FieldKey).ShouldNotContain("block.embed");
    }

    [Fact]
    public void SkipsValuesThatConflictAndAddsTheRest()
    {
        var installed = new FieldDraft("Note", "Comment", false, [new FieldProperty("text", "Text", PropertyKind.Text)], [], []);
        var mine = installed with
        {
            Properties = [.. installed.Properties, new FieldProperty("tone", "Tone", PropertyKind.Integer),
                new FieldProperty("when", "When", PropertyKind.Date, SchemaProperty: "dateCreated")]
        };
        var field = Published("block.note", installed, mine);
        var starter = installed with
        {
            Properties =
            [
                .. installed.Properties,
                new FieldProperty("tone", "Tone", PropertyKind.Text),                                  // key taken, other kind
                new FieldProperty("created", "Created", PropertyKind.Date, SchemaProperty: "dateCreated"), // schema.org taken
                new FieldProperty("must", "Must", PropertyKind.Text, Required: true),                  // required
                new FieldProperty("caption", "Caption", PropertyKind.Text),                            // added
            ],
            Style = [new StyleProperty("align", "Align", ["start", "center"])],
        };

        var merge = Merge(starter, field);

        merge.AddProperties.Select(p => p.Key).ShouldBe(["caption"]);
        merge.AddStyle.Select(s => s.Key).ShouldBe(["align"]);
        merge.Conflicts.Select(c => (c.Key, c.Code)).ShouldBe(
        [
            ("tone", StarterConflictCodes.KeyTaken), ("created", StarterConflictCodes.SchemaPropertyTaken), ("must", StarterConflictCodes.Required),
        ]);
        merge.Draft.Properties.Single(p => p.Key == "tone").Kind.ShouldBe(PropertyKind.Integer);
        // After the nearest value before it in the starter that the tenant has (tone), not at the end.
        merge.Draft.Properties.Select(p => p.Key).ShouldBe(["text", "tone", "caption", "when"]);
    }

    [Fact]
    public void RequiredChildrenAreLeftOut()
    {
        var installed = new FieldDraft("Box", "WebPageElement", false, [new FieldProperty("text", "Text", PropertyKind.Text)], [], []);
        var field = Published("block.box", installed);

        var merge = Merge(installed with { Children = [new ChildRule("block.text", Min: 1)] }, field);

        merge.HasChanges.ShouldBeFalse();
        merge.Conflicts.ShouldHaveSingleItem().Code.ShouldBe(StarterConflictCodes.Required);
        merge.Draft.ShouldBeSameAs(field.Draft);
    }

    [Fact]
    public void AddsTheGroupAnAddedValueNeedsOnlyWhenTheFieldHasGroups()
    {
        PropertyGroup main = new("main", "Main"), seo = new("seo", "SEO");
        var installed = new FieldDraft("Post", "Article", true, [new FieldProperty("headline", "Headline", PropertyKind.Text)], [], [], Groups: [main], UrlPrefix: "g");
        var starter = installed with { Properties = [.. installed.Properties, new FieldProperty("noindex", "No index", PropertyKind.Boolean, Group: "seo")], Groups = [main, seo] };

        var grouped = Merge(starter, Published("post.g", installed));
        grouped.AddGroups.ShouldBe([seo]);
        grouped.Draft.Groups.ShouldBe([main, seo]);
        grouped.Draft.Properties.Single(p => p.Key == "noindex").Group.ShouldBe("seo");

        var flat = Merge(starter, Published("post.f", installed with { Groups = null }));
        flat.AddGroups.ShouldBeEmpty();
        flat.Draft.Groups.ShouldBeNull();
        flat.Draft.Properties.Single(p => p.Key == "noindex").Group.ShouldBeNull();
    }

    [Fact]
    public void IsIdempotent()
    {
        var field = Published("block.section", OldSection);
        var first = Merge(NewSection, field);
        field.EditDraft(first.Draft, Now);
        field.Publish(first.Draft.Children.ToDictionary(c => c.FieldKey, _ => 1), "admin-1", Now, starterUpgrade: first.Note());

        var again = Merge(NewSection, field);

        again.HasChanges.ShouldBeFalse();
        again.Conflicts.ShouldBeEmpty();
        field.GetVersion(2)!.Snapshot.StarterUpgrade!.Children.ShouldBe(["block.embed", "block.factbox", "block.correction"]);
        field.GetVersion(2)!.PublishedBy.ShouldBe("admin-1");
    }

    [Fact]
    public void APinBehindAStarterUpdatedVersionNeedsRepublishing()
    {
        var field = Published("block.section", OldSection);
        field.EditDraft(NewSection, Now);
        field.Publish(NewSection.Children.ToDictionary(c => c.FieldKey, _ => 1), "admin-1", Now, starterUpgrade: new([], [], [], [], []));
        var versions = field.Versions.Select(v => v.Snapshot).ToList();

        StarterUpgrades.BehindAStarterUpdate(new PinnedChild("block.section", 1, 0, null), versions).ShouldBeTrue();
        StarterUpgrades.BehindAStarterUpdate(new PinnedChild("block.section", 2, 0, null), versions).ShouldBeFalse();
    }

    // ───── Re-pins to a newer version published by hand (fix3) ─────

    private static IReadOnlyList<FieldSnapshot> History(FieldDefinition field) => [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)];

    [Fact]
    public void AHandPublishedVersionWithTheStartersAdditionsIsACatchUp()
    {
        // acme: v1 as installed, v2 published by an admin with the new blocks added by hand (no starter note).
        var field = Published("block.section", OldSection, NewSection);

        var catchUp = StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 1).ShouldNotBeNull();

        catchUp.Version.ShouldBe(2);
        catchUp.Brings.ShouldBe(["block.embed", "block.factbox", "block.correction"]);
        StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 2).ShouldBeNull();
    }

    [Fact]
    public void AHandVersionThatTookSomethingOutStillCatchesUp()
    {
        // The tenant took the quote out in v2 and added the blocks: the merge has nothing to add (the quote stays out).
        var mine = NewSection with { Children = [.. NewSection.Children.Where(c => c.FieldKey != "block.quote")] };
        var field = Published("block.section", OldSection, mine);

        StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 1).ShouldNotBeNull().Brings.ShouldNotContain("block.quote");
    }

    [Fact]
    public void AHandVersionMissingSomeOfTheStartersAdditionsIsNoCatchUp()
    {
        // v2 has the embed only: the starter update itself brings the rest (and re-pins on its own note).
        var partial = NewSection with { Children = [.. NewSection.Children.Where(c => c.FieldKey is not ("block.factbox" or "block.correction"))] };
        var field = Published("block.section", OldSection, partial);

        StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 1).ShouldBeNull();
    }

    [Fact]
    public void AHandVersionWithNothingOfTheStartersIsNoCatchUp()
    {
        // v2 only relabels: nothing the starter added comes with the re-pin, so the update has no business publishing it.
        var relabeled = OldSection with { Title = "قسم" };
        var field = Published("block.section", OldSection, relabeled, NewSection);

        StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 2).ShouldNotBeNull().Version.ShouldBe(3);
        StarterUpgrades.HandCatchUp(NewSection, History(Published("block.section", OldSection, relabeled)), pinned: 1).ShouldBeNull();
    }

    [Fact]
    public void TheTenantsOwnFieldUnderAStarterKeyIsNoCatchUp()
    {
        var own = OldSection with { SchemaType = "CreativeWork" };
        var field = Published("block.section", own, own with { Children = NewSection.Children });

        StarterUpgrades.HandCatchUp(NewSection, History(field), pinned: 1).ShouldBeNull();
    }

    [Fact]
    public void RepinConflictsNameWhatContentMadeBeforeWouldFail()
    {
        var before = OldSection with
        {
            Properties = [new FieldProperty("note", "Note", PropertyKind.Text), new FieldProperty("count", "Count", PropertyKind.Integer)]
        };
        var after = before with
        {
            Properties =
            [
                new FieldProperty("note", "Note", PropertyKind.Text, Required: true),
                new FieldProperty("count", "Count", PropertyKind.Text),
                new FieldProperty("extra", "Extra", PropertyKind.Text, Required: true),
                new FieldProperty("optional", "Optional", PropertyKind.Text),
            ],
            Children = [.. before.Children.Select(c => c.FieldKey == "block.quote" ? c with { Min = 1 } : c), new ChildRule("block.mine", Min: 2), new ChildRule("block.free")]
        };

        var conflicts = StarterUpgrades.RepinConflicts(before, after);

        conflicts.Select(c => (c.Key, c.Code)).ShouldBe(
        [
            ("note", StarterConflictCodes.Required),
            ("count", StarterConflictCodes.KindChanged),
            ("extra", StarterConflictCodes.Required),
            ("block.quote", StarterConflictCodes.Required),
            ("block.mine", StarterConflictCodes.Required),
        ]);
    }

    [Fact]
    public void AddingOptionalBlocksAndTakingThingsOutIsSafe()
    {
        var to = NewSection with { Children = [.. NewSection.Children.Where(c => c.FieldKey != "block.quote")] };

        StarterUpgrades.RepinConflicts(OldSection, to).ShouldBeEmpty();
    }
}
