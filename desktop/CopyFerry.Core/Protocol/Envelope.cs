using System.Text.Json;

namespace CopyFerry.Core.Protocol;

/// <summary>One WebSocket message: {"type","id","ts","data"} (SPEC section 8).</summary>
public sealed record Envelope(string Type, string Id, long Ts, JsonElement Data)
{
    public const int ProtocolVersion = 1;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Envelope Create(string type, object? data = null) =>
        new(type, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            JsonSerializer.SerializeToElement(data ?? new { }, Json));

    public static Envelope Parse(ReadOnlySpan<byte> utf8)
    {
        var e = JsonSerializer.Deserialize<Envelope>(utf8, Json) ?? throw new JsonException("Empty message");
        if (string.IsNullOrEmpty(e.Type) || string.IsNullOrEmpty(e.Id)) throw new JsonException("Missing type or id");
        return e;
    }

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public T DataAs<T>() => Data.Deserialize<T>(Json) ?? throw new JsonException($"Bad data for {Type}");
}

public static class MessageTypes
{
    public const string Hello = "hello";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string ClipboardPush = "clipboard.push";
    public const string TransferOffer = "transfer.offer";
    public const string TransferAccept = "transfer.accept";
    public const string TransferReject = "transfer.reject";
    public const string TransferProgress = "transfer.progress";
    public const string TransferCancel = "transfer.cancel";
    public const string TransferDone = "transfer.done";
    public const string TransferFailed = "transfer.failed";
    public const string DeviceUnpair = "device.unpair";
}

public sealed record HelloData(string DeviceId, string Name, string AppVersion, int Protocol, string[] Capabilities);

/// <summary>HTTP error body: {"code":"DISK_FULL","message":"..."}.</summary>
public sealed record ApiError(string Code, string Message);
