using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// The data of <c>dynamicfields.display-published.v1</c>: a display of <see cref="Field"/> changed for renderers, so they
/// drop what they hold for that field (resolved displays, rendered HTML) and resolve again. The module has no contracts
/// package, so each consumer keeps its own copy of this shape.
/// </summary>
/// <param name="Field">The field key (<c>block.image</c>).</param>
/// <param name="Display">The display key (<c>card</c>).</param>
/// <param name="Revision">The revision published (when <paramref name="Removed"/>: the last one the display had).</param>
/// <param name="Fits">The field versions the revision fits (<c>^3</c>, <c>3</c>, <c>3-5</c>).</param>
/// <param name="Removed">The display was deleted: renderers fall back to the field's other displays or its starter layout.</param>
/// <param name="At">When it happened.</param>
public sealed record DisplayPublication(string Field, string Display, int Revision, string Fits, bool Removed, DateTimeOffset At);

/// <summary>
/// Adds the module's integration events to the outbox of the save that makes the change: call before saving the display;
/// the platform sends them once the save commits, and never when it fails.
/// </summary>
public sealed class DisplayEvents(IIntegrationEvents events)
{
    public const string DisplayPublished = "dynamicfields.display-published.v1";

    /// <param name="revision">The revision just published.</param>
    public void Published(DisplaySnapshot revision, DateTimeOffset now) =>
        events.Publish(DisplayPublished, new DisplayPublication(revision.Field, revision.Key, revision.Revision, revision.Fits, false, now),
            subject: $"field:{revision.Field}");

    /// <summary>A published display is being deleted (a display never published raises nothing).</summary>
    public void Removed(FieldDisplay display, DateTimeOffset now)
    {
        if (display.Published?.Snapshot is not { } last) return;
        events.Publish(DisplayPublished, new DisplayPublication(display.FieldKey, display.Key, last.Revision, last.Fits, true, now),
            subject: $"field:{display.FieldKey}");
    }
}
