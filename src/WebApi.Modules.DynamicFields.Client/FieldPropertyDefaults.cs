namespace soft.square.net.WebApi.Modules.DynamicFields.Client;

// Hand-written part of the generated FieldProperty (kept out of Generated/, so regenerating the client leaves it).
// Mirrors FieldProperty.DefaultNow and the formats in the Core model; the server's check is the one that counts.
public partial class FieldProperty
{
    /// <summary>The default keyword for the current date and time, resolved when a new value is created.</summary>
    public const string DefaultNow = "now";

    /// <summary>The editor formats a Date property may use.</summary>
    public static IReadOnlyList<string> DateFormats { get; } = ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "d MMM yyyy"];

    /// <summary>The editor formats a DateTime property may use.</summary>
    public static IReadOnlyList<string> DateTimeFormats { get; } =
        ["yyyy-MM-dd HH:mm", "dd/MM/yyyy HH:mm", "MM/dd/yyyy hh:mm tt"];
}
