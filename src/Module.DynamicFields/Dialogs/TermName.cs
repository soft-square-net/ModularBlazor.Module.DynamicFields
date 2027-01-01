namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>A taxonomy term as a chip shows it: its name, and what tells it apart (its path or vocabulary) on hover.</summary>
public sealed record TermName(string Name, string? Detail);
