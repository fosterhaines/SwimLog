using Microsoft.JSInterop;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// Reads and writes <see cref="WorkoutDraft"/>s in the browser's localStorage. Best effort: a lost
/// connection or full storage must never break the form, so failures are swallowed.
/// </summary>
public sealed class DraftStore(IJSRuntime js)
{
    private string? _storedFingerprint;   // what was last written; null = nothing stored by this store

    /// <summary>True once something has been written and not cleared.</summary>
    public bool HasStored => _storedFingerprint is not null;

    /// <summary>Writes the draft unless <paramref name="fingerprint"/> says it is what is already stored.</summary>
    public async Task SaveAsync(string key, WorkoutDraft draft, string fingerprint)
    {
        if (fingerprint == _storedFingerprint) return;
        if (await TryAsync("localStorage.setItem", key, draft.Serialize()))
            _storedFingerprint = fingerprint;
    }

    public async Task ClearAsync(string key)
    {
        if (await TryAsync("localStorage.removeItem", key))
            _storedFingerprint = null;
    }

    private async Task<bool> TryAsync(string identifier, params object?[] args)
    {
        try
        {
            await js.InvokeVoidAsync(identifier, args);
            return true;
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException or InvalidOperationException)
        {
            return false;
        }
    }
}
