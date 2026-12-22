using CopyFerry.Core.Pairing;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;

namespace CopyFerry.Server;

public sealed record PairStartRequest(string? Token, string? DeviceId, string? Name, string? Platform);
public sealed record PairStartResponse(string PairingId);
public sealed record PairFinishRequest(string? PairingId);
public sealed record PairFinishResponse(string Secret, string PcId, string Name);
public sealed record ManualStartRequest(string? DeviceId, string? Name, string? Platform);
public sealed record ManualStartResponse(string PairingId, string Commitment);
public sealed record ManualRevealRequest(string? PairingId, string? PhoneNonce);
public sealed record ManualRevealResponse(string PcNonce);

/// <summary>The HTTPS + WebSocket server inside the desktop process (SPEC sections 5 to 8). The PC is the only server.</summary>
public sealed class CopyFerryServer : IAsyncDisposable
{
    public const int PortAttempts = 10; // 47820 to 47829

    readonly WebApplication _app;

    CopyFerryServer(WebApplication app, int port)
    {
        _app = app;
        Port = port;
    }

    public int Port { get; }

    /// <summary>
    /// Starts on <paramref name="basePort"/>, or the next free one of <see cref="PortAttempts"/>.
    /// Port 0 picks any free port (tests). Throws <see cref="IOException"/> when none is free.
    /// </summary>
    public static async Task<CopyFerryServer> StartAsync(X509Certificate2 cert, PairingService pairing, DeviceStore devices,
        ConnectionHub hub, int basePort, IPAddress? bindTo = null)
    {
        var attempts = basePort == 0 ? 1 : PortAttempts;
        for (var i = 0; ; i++)
        {
            var app = Build(cert, pairing, devices, hub, basePort + i, bindTo ?? IPAddress.Any);
            try
            {
                await app.StartAsync();
                var bound = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;
                return new CopyFerryServer(app, bound);
            }
            catch (IOException) when (i + 1 < attempts)
            {
                await app.DisposeAsync();
            }
        }
    }

    static WebApplication Build(X509Certificate2 cert, PairingService pairing, DeviceStore devices, ConnectionHub hub, int port, IPAddress ip)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        // shortcut: no request logging, so nothing can leak secrets or clipboard text; add a filtered log for "Export logs" in M7.
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k => k.Listen(ip, port, l =>
            l.UseHttps(cert, h => h.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13)));

        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("pair", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        var app = builder.Build();
        app.UseRateLimiter();
        app.UseWebSockets();

        app.MapPost("/v1/pair/start", (PairStartRequest body) =>
            pairing.Start(body.Token, body.DeviceId, body.Name, body.Platform) is { } r
                ? Results.Ok(new PairStartResponse(r.Id))
                : Error(StatusCodes.Status401Unauthorized, "TOKEN_INVALID", "The pairing code is wrong, used or expired."))
            .RequireRateLimiting("pair");

        // Manual pairing: the code each side shows uses the certificate it actually sees, so a man in the middle shows a different code.
        var certFingerprint = SHA256.HashData(cert.RawData);

        app.MapPost("/v1/pair/manual/start", (ManualStartRequest body) =>
            pairing.StartManual(body.DeviceId, body.Name, body.Platform) is { } r
                ? Results.Ok(new ManualStartResponse(r.Id, r.Commitment!))
                : Error(StatusCodes.Status409Conflict, "PAIRING_CLOSED", "Open Pair a phone on the PC first."))
            .RequireRateLimiting("pair");

        app.MapPost("/v1/pair/manual/reveal", (ManualRevealRequest body) =>
            pairing.Reveal(body.PairingId, body.PhoneNonce, certFingerprint) is { } pcNonce
                ? Results.Ok(new ManualRevealResponse(Secrets.ToBase64Url(pcNonce)))
                : Error(StatusCodes.Status403Forbidden, "PAIRING_REJECTED", "Pairing was rejected or timed out."));

        // The phone user said the codes differ, or left the screen: close the PC dialog.
        app.MapPost("/v1/pair/cancel", (PairFinishRequest body) =>
        {
            if (body.PairingId != null) pairing.Decide(body.PairingId, false);
            return Results.NoContent();
        });

        app.MapPost("/v1/pair/finish", async (PairFinishRequest body, CancellationToken ct) =>
            await pairing.FinishAsync(body.PairingId, ct) is { } secret
                ? Results.Ok(new PairFinishResponse(Secrets.ToBase64Url(secret), hub.PcId, hub.PcName))
                : Error(StatusCodes.Status403Forbidden, "PAIRING_REJECTED", "Pairing was rejected or timed out."));

        app.Map("/v1/ws", async (HttpContext ctx) =>
        {
            if (Authenticate(ctx, devices) is not { } device)
            {
                await Error(StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Unknown device or wrong secret.").ExecuteAsync(ctx);
                return;
            }
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                await Error(StatusCodes.Status400BadRequest, "WEBSOCKET_REQUIRED", "Connect with a WebSocket.").ExecuteAsync(ctx);
                return;
            }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await hub.RunAsync(ws, device, ctx.RequestAborted);
        });

        return app;
    }

    /// <summary>X-Device-Id plus Authorization: Bearer &lt;secret&gt; (SPEC section 7).</summary>
    internal static Device? Authenticate(HttpContext ctx, DeviceStore devices)
    {
        var id = ctx.Request.Headers["X-Device-Id"].ToString();
        var auth = ctx.Request.Headers.Authorization.ToString();
        if (id.Length == 0 || !auth.StartsWith("Bearer ", StringComparison.Ordinal)) return null;
        return Secrets.FromBase64Url(auth["Bearer ".Length..].Trim()) is { } secret ? devices.Authenticate(id, secret) : null;
    }

    static IResult Error(int status, string code, string message) => Results.Json(new ApiError(code, message), statusCode: status);

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
