namespace soft.square.net.WebApi.Modules.DynamicFields.Core;

/// <summary>
/// Runs several saves as one: either all of them are stored or none (a pack's fields and displays). The work may run
/// again after a transient database error, so it loads what it changes itself.
/// </summary>
public interface IPackTransaction
{
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct);
}
