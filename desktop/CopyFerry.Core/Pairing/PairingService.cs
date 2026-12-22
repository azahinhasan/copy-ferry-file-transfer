using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using System.Security.Cryptography;

namespace CopyFerry.Core.Pairing;

/// <summary>Shown in the QR code (D-04). One use, expires after <see cref="PairingService.TokenLifetime"/>.</summary>
public sealed record PairingTicket(string Token, DateTimeOffset ExpiresAt);

/// <summary>A phone that presented a valid token and waits for the PC user to Allow (D-05).</summary>
public sealed class PairingRequest(string id, string deviceId, string name, string platform)
{
    public string Id { get; } = id;
    public string DeviceId { get; } = deviceId;
    public string Name { get; } = name;
    public string Platform { get; } = platform;
    internal TaskCompletionSource<bool> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal int Finishing;
}

/// <summary>QR pairing (SPEC section 7). Manual pairing joins in M7.</summary>
public sealed class PairingService(DeviceStore devices, TimeProvider time)
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan DecisionTimeout = TimeSpan.FromSeconds(60);

    readonly Lock _lock = new();
    readonly Dictionary<string, PairingRequest> _pending = [];
    PairingTicket? _ticket;

    /// <summary>A phone asks to pair. Raised on a server thread; answer with <see cref="Decide"/>.</summary>
    public event Action<PairingRequest>? Requested;

    /// <summary>Opens the pairing window with a new token, replacing any earlier one.</summary>
    public PairingTicket OpenWindow()
    {
        lock (_lock) return _ticket = new PairingTicket(Secrets.ToBase64Url(Secrets.Random32()), time.GetUtcNow() + TokenLifetime);
    }

    public void CloseWindow()
    {
        lock (_lock) _ticket = null;
    }

    public bool IsOpen
    {
        get { lock (_lock) return _ticket != null && time.GetUtcNow() < _ticket.ExpiresAt; }
    }

    /// <summary>Checks and uses up the token. Null when the token is wrong, used or expired.</summary>
    public PairingRequest? Start(string? token, string? deviceId, string? name, string? platform)
    {
        if (!IsValidId(deviceId) || string.IsNullOrWhiteSpace(name) || Secrets.FromBase64Url(token) is not { } given) return null;

        PairingRequest request;
        lock (_lock)
        {
            if (_ticket == null || time.GetUtcNow() >= _ticket.ExpiresAt) return null;
            if (!CryptographicOperations.FixedTimeEquals(Secrets.FromBase64Url(_ticket.Token), given)) return null;
            _ticket = null; // one use
            request = new PairingRequest(Guid.NewGuid().ToString(), deviceId!, Clean(name), string.IsNullOrWhiteSpace(platform) ? "android" : Clean(platform));
            _pending[request.Id] = request;
        }
        // No answer within the timeout rejects, even if the phone never calls finish.
        new CancellationTokenSource(DecisionTimeout, time).Token.Register(() =>
        {
            request.Decision.TrySetResult(false);
            lock (_lock) if (request.Finishing == 0) _pending.Remove(request.Id);
        });
        Requested?.Invoke(request);
        return request;
    }

    public void Decide(string requestId, bool allow)
    {
        lock (_lock)
            if (_pending.TryGetValue(requestId, out var r)) r.Decision.TrySetResult(allow);
    }

    /// <summary>
    /// Waits for the PC user's answer. On Allow stores the device and returns its new secret.
    /// Reject, no answer within <see cref="DecisionTimeout"/>, or an unknown id return null.
    /// </summary>
    public async Task<byte[]?> FinishAsync(string? requestId, CancellationToken ct = default)
    {
        PairingRequest? r;
        lock (_lock)
            if (requestId == null || !_pending.TryGetValue(requestId, out r)) return null;
        if (Interlocked.Exchange(ref r.Finishing, 1) == 1) return null; // only one finish per request

        bool allowed;
        try { allowed = await r.Decision.Task.WaitAsync(DecisionTimeout, time, ct); }
        catch (TimeoutException) { allowed = false; }
        catch (OperationCanceledException) { allowed = false; }
        finally
        {
            lock (_lock) _pending.Remove(r.Id);
            r.Decision.TrySetResult(false); // closes the dialog if it is still open
        }

        if (!allowed) return null;
        var secret = Secrets.Random32();
        devices.Add(r.DeviceId, r.Name, r.Platform, secret);
        return secret;
    }

    /// <summary>Completes when the request is answered (or times out), so the UI can close its dialog.</summary>
    public static Task WhenDecided(PairingRequest r) => r.Decision.Task;

    static bool IsValidId(string? id) => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    static string Clean(string s)
    {
        var t = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > 32 ? t[..32] : t;
    }
}
