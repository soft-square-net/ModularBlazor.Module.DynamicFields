using soft.square.net.Module.DynamicFields.Displays;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>What the design canvas's undo keeps: the trees as they were.</summary>
public class DisplaySnapshotTests
{
    [Fact]
    public void RestoringASnapshotPutsTheTreesBack()
    {
        var editor = DisplayEditor.From("card", null, new RM.DisplayTrees(new RM.DisplayNode { Kind = "stack", Id = "root" }));
        var before = editor.Snapshot();
        editor.Add(RM.Device.Default, null, "divider");

        editor.Restore(before);

        DisplayEditor.Count(editor.Tree(RM.Device.Default)!).ShouldBe(1);
    }
}
