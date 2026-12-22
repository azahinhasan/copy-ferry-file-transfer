using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using System.Security.Cryptography;

namespace CopyFerry.Core.Pairing;

/// <summary>Shown in the QR code (D-04). One use, expires after <see cref="PairingService.TokenLifetime"/>.</summary>
public sealed record PairingTicket(string Token, DateTimeOffset ExpiresAt);

/// <summary>A phone that presented a valid token (or started manual pairing) and waits for the PC user to Allow (D-05).</summary>
public sealed class PairingRequest(string id, string deviceId, string name, string platform)
{
    public string Id { get; } = id;
    public string DeviceId { get; } = deviceId;
    public string Name { get; } = name;
    public string Platform { get; } = platform;
    /// <summary>Manual pairing only: the 6 digits D-05 shows, set once the phone sent its nonce.</summary>
    public string? Code { get; internal set; }
    /// <summary>Manual pairing only: hex SHA-256 of the PC nonce, sent before the phone reveals its own.</summary>
    public string? Commitment { get; private init; }
    internal byte[]? PcNonce { get; private init; }

    internal static PairingRequest Manual(string deviceId, string name, string platform)
    {
        var nonce = Secrets.Random32();
        return new(Guid.NewGuid().ToString(), deviceId, name, platform) { PcNonce = nonce, Commitment = PairingCode.Commitment(nonce) };
    }
    internal TaskCompletionSource<bool> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal int Finishing;
}

/// <summary>QR and manual pairing (SPEC section 7). One pairing per open window, whichever way it starts.</summary>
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
            request = new PairingRequest(Guid.NewGuid().ToString(), deviceId!, Clean(name), Platform(platform));
            _pending[request.Id] = request;
        }
        ExpireLater(request);
        Requested?.Invoke(request);
        return request;
    }

    /// <summary>
    /// Manual pairing step 1 (no token: the open window is the permission). Null when the window is closed or the input is bad.
    /// The PC user is asked only after <see cref="Reveal"/>, when the code exists.
    /// </summary>
    public PairingRequest? StartManual(string? deviceId, string? name, string? platform)
    {
        if (!IsValidId(deviceId) || string.IsNullOrWhiteSpace(name)) return null;
        PairingRequest request;
        lock (_lock)
        {
            if (_ticket == null || time.GetUtcNow() >= _ticket.ExpiresAt) return null;
            _ticket = null; // one pairing per window
            request = PairingRequest.Manual(deviceId!, Clean(name), Platform(platform));
            _pending[request.Id] = request;
        }
        ExpireLater(request);
        return request;
    }

    /// <summary>
    /// Manual pairing step 2: takes the phone's nonce, works out the code with this PC's certificate and asks the PC user.
    /// Returns the PC nonce for the phone to check against the commitment; null for an unknown id, a QR request or a second call.
    /// </summary>
    public byte[]? Reveal(string? requestId, string? phoneNonce, byte[] certFingerprint)
    {
        if (Secrets.FromBase64Url(phoneNonce) is not { Length: 32 } nonce) return null;
        PairingRequest? r;
        lock (_lock)
        {
            if (requestId == null || !_pending.TryGetValue(requestId, out r) || r.PcNonce == null || r.Code != null) return null;
            r.Code = PairingCode.Compute(certFingerprint, r.PcNonce, nonce);
        }
        Requested?.Invoke(r);
        return r.PcNonce;
    }

    // No answer within the timeout rejects, even if the phone never calls finish.
    void ExpireLater(PairingRequest request) =>
        new CancellationTokenSource(DecisionTimeout, time).Token.Register(() =>
        {
            request.Decision.TrySetResult(false);
            lock (_lock) if (request.Finishing == 0) _pending.Remove(request.Id);
        });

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
            if (requestId == null || !_pending.TryGetValue(requestId, out r) || (r.PcNonce != null && r.Code == null)) return null; // manual: reveal first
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

    static string Platform(string? p) => string.IsNullOrWhiteSpace(p) ? "android" : Clean(p);

    static bool IsValidId(string? id) => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    static string Clean(string s)
    {
        var t = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > 32 ? t[..32] : t;
    }
}
