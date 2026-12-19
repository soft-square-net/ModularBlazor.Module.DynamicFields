using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// Where the form mode an editor chose for a field is kept: per user and per field, on the server, through the Platform's
/// user preferences (module <c>dynamicfields</c>, key <c>form-mode:{fieldKey}</c>, the mode's key as a JSON string). The
/// field's default mode applies until the user chooses; shift roles never set it. A preference is a convenience: when it
/// cannot be read or kept, the editor still works with the field's default and keeps the choice for the session.
/// </summary>
public interface IFormModePreferences
{
    /// <summary>The mode the user last chose for a field, or null.</summary>
    ValueTask<string?> GetAsync(string fieldKey, CancellationToken cancellationToken = default);

    /// <summary>Keeps the user's choice (null forgets it). False when only this session keeps it.</summary>
    Task<bool> SetAsync(string fieldKey, string? mode, CancellationToken cancellationToken = default);
}

/// <summary>The preference module and key (the Platform's <c>UserPreferenceKeys.DynamicFields</c> and <c>FormMode(fieldKey)</c>).</summary>
public static class FormModePreferenceKeys
{
    public const string Module = "dynamicfields";

    public static string For(string fieldKey) => $"form-mode:{fieldKey}";
}

/// <summary>Kept in memory only: tests, and hosts without user preferences (the choice lasts for the session).</summary>
public sealed class SessionFormModePreferences : IFormModePreferences
{
    private readonly ConcurrentDictionary<string, string> _modes = new(StringComparer.Ordinal);

    public ValueTask<string?> GetAsync(string fieldKey, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(_modes.TryGetValue(fieldKey, out var mode) ? mode : null);

    public Task<bool> SetAsync(string fieldKey, string? mode, CancellationToken cancellationToken = default)
    {
        if (mode is null) _modes.TryRemove(fieldKey, out _);
        else _modes[fieldKey] = mode;
        return Task.FromResult(true);
    }
}

/// <summary>
/// The Platform's <c>IUserPreferences</c> (Abstractions, Platform 1.0.0-preview.21 and later), found in the host's
/// services at run time: this module builds against an older Platform package that does not have the contract yet, so it
/// calls the host's service by its name. With no such service (an older host), or when the host refuses or cannot be
/// reached, the choice stays in this session (<see cref="SessionFormModePreferences"/>).
/// <para>
/// Once the module pins Platform preview.21 or later, replace this class with direct calls:
/// <c>Preferences.GetAsync&lt;string&gt;(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(key))</c>.
/// </para>
/// </summary>
public sealed class PlatformFormModePreferences : IFormModePreferences
{
    /// <summary>The contract's full name, in the host's Abstractions assembly.</summary>
    public const string ContractName = "soft.square.net.ModularBlazor.Abstractions.Preferences.IUserPreferences";

    private static readonly SessionFormModePreferences Session = new();

    private readonly object? _preferences;
    private readonly MethodInfo? _get;
    private readonly MethodInfo? _set;

    public PlatformFormModePreferences(IServiceProvider services)
    {
        var contract = FindContract();
        if (contract is null || services.GetService(contract) is not { } preferences) return;
        _get = contract.GetMethod("GetAsync", [typeof(string), typeof(string), typeof(CancellationToken)]);
        _set = contract.GetMethod("SetAsync", [typeof(string), typeof(string), typeof(JsonElement?), typeof(CancellationToken)]);
        if (_get is not null && _set is not null) _preferences = preferences;
    }

    /// <summary>Whether the host keeps preferences on the server (else only this session does).</summary>
    public bool OnServer => _preferences is not null;

    private static Type? FindContract()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetName().Name == "soft.square.net.ModularBlazor.Abstractions" && assembly.GetType(ContractName) is { IsInterface: true } type)
                return type;
        return null;
    }

    public async ValueTask<string?> GetAsync(string fieldKey, CancellationToken cancellationToken = default)
    {
        if (_preferences is null) return await Session.GetAsync(fieldKey, cancellationToken);
        try
        {
            var pending = _get!.Invoke(_preferences, [FormModePreferenceKeys.Module, FormModePreferenceKeys.For(fieldKey), cancellationToken])!;
            var task = (Task<JsonElement?>)pending.GetType().GetMethod("AsTask")!.Invoke(pending, null)!;
            var value = await task;
            return value is { ValueKind: JsonValueKind.String } text ? text.GetString() : await Session.GetAsync(fieldKey, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return await Session.GetAsync(fieldKey, cancellationToken); // a convenience, never an error
        }
    }

    public async Task<bool> SetAsync(string fieldKey, string? mode, CancellationToken cancellationToken = default)
    {
        await Session.SetAsync(fieldKey, mode, cancellationToken);
        if (_preferences is null) return false;
        try
        {
            JsonElement? value = mode is null ? null : JsonSerializer.SerializeToElement(mode);
            await (Task)_set!.Invoke(_preferences, [FormModePreferenceKeys.Module, FormModePreferenceKeys.For(fieldKey), value, cancellationToken])!;
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false; // UserPreferenceException (refused, unreachable): the session keeps it
        }
    }
}
