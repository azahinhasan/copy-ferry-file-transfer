using CopyFerry.Core.Protocol;
using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CopyFerry.Core.Transfers;

public enum TransferDirection { Incoming, Outgoing }

/// <summary>SPEC section 9. Queued, paused and resume arrive with M6.</summary>
public enum TransferState { Waiting, Transferring, Done, Failed, Cancelled }

public sealed class TransferFile(TransferFileInfo info, string? sourcePath = null)
{
    public TransferFileInfo Info { get; } = info;
    /// <summary>Outgoing: the file on this PC.</summary>
    public string? SourcePath { get; } = sourcePath;
    /// <summary>Incoming: where it was saved, once done.</summary>
    public string? SavedPath { get; internal set; }
    public bool Done { get; internal set; }
    internal string? SafeRelative;
    internal string? PartPath;
    internal string? Sha256; // what this side read or wrote
}

public sealed class Transfer
{
    internal Transfer(string id, string deviceId, TransferDirection direction, IReadOnlyList<TransferFile> files)
    {
        Id = id;
        DeviceId = deviceId;
        Direction = direction;
        Files = files;
        TotalBytes = files.Sum(f => f.Info.Size);
    }

    public string Id { get; }
    public string DeviceId { get; }
    public TransferDirection Direction { get; }
    public IReadOnlyList<TransferFile> Files { get; }
    public long TotalBytes { get; }
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.Now;
    public TransferState State { get; internal set; } = TransferState.Waiting;
    public string? ErrorCode { get; internal set; }
    public bool IsActive => State is TransferState.Waiting or TransferState.Transferring;

    long _done;
    public long DoneBytes => Interlocked.Read(ref _done);
    internal void Add(long n) => Interlocked.Add(ref _done, n);
    internal CancellationTokenSource Cts { get; } = new();
}

/// <summary>
/// Files in both directions (SPEC sections 8 and 9). Streams with 256 KB buffers, writes to a ".part" file,
/// checks the receiver's SHA-256 against the sender's, then renames. Error codes match docs/PROTOCOL.md.
/// </summary>
public sealed class TransferManager(Func<string> saveRoot)
{
    public const int BufferSize = 256 * 1024;
    public const int MaxFiles = 10_000;
    /// <summary>Kept free on the save drive so a transfer never fills it to the last byte.</summary>
    const long SpaceMargin = 64L * 1024 * 1024;

    readonly ConcurrentDictionary<string, Transfer> _all = new();

    /// <summary>A transfer was added or changed state (not raised for progress; poll <see cref="Transfer.DoneBytes"/>).</summary>
    public event Action? Changed;

    /// <summary>A transfer stopped because of something on this PC (cancel, disk full...). The phone should be told.</summary>
    public event Action<Transfer>? EndedHere;

    /// <summary>A transfer reached Done, Failed or Cancelled (once). History records it from here.</summary>
    public event Action<Transfer>? Finished;

    public IEnumerable<Transfer> All => _all.Values.OrderByDescending(t => t.CreatedAt);

    /// <summary>
    /// Accept files: Ask every time. Asked before a phone's offer is accepted; false rejects it.
    /// Null accepts at once (Always). The server waits at most <see cref="ApproveTimeout"/>.
    /// </summary>
    public Func<string, TransferOfferData, Task<bool>>? Approve { get; set; }
    /// <summary>60 s; the phone waits up to 75 s for the answer (PROTOCOL.md).</summary>
    public TimeSpan ApproveTimeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Asks <see cref="Approve"/>; no answer in time counts as no.</summary>
    public async Task<bool> ApproveAsync(string deviceId, TransferOfferData offer)
    {
        if (Approve is not { } ask) return true;
        try { return await ask(deviceId, offer).WaitAsync(ApproveTimeout); }
        catch (TimeoutException) { return false; }
    }

    public string SaveRoot => saveRoot();

    // ---- Phone to PC ----

    /// <summary><c>POST /v1/transfers</c>. Returns null when accepted, otherwise an error code.</summary>
    public string? OfferIncoming(string deviceId, TransferOfferData? offer)
    {
        if (offer?.Files is not { Length: > 0 and <= MaxFiles } files || !IsId(offer.TransferId)) return "BAD_OFFER";
        if (files.Any(f => f.Size < 0 || !IsId(f.FileId)) || files.Select(f => f.FileId).Distinct().Count() != files.Length) return "BAD_OFFER";
        if (_all.ContainsKey(offer.TransferId)) return "BAD_OFFER";

        var root = SaveRoot;
        try
        {
            Directory.CreateDirectory(root);
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!).AvailableFreeSpace;
            if (free < files.Sum(f => f.Size) + SpaceMargin) return "DISK_FULL";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "FOLDER_NOT_WRITABLE"; }

        var list = files.Select(f => new TransferFile(f) { SafeRelative = FileNames.SanitizeRelative(f.RelativePath) }).ToList();
        Add(new Transfer(offer.TransferId, deviceId, TransferDirection.Incoming, list));
        return null;
    }

    /// <summary><c>PUT /v1/transfers/{id}/files/{fileId}</c>: streams the body to a ".part" file. Null when the whole file arrived.</summary>
    public async Task<string?> ReceiveFileAsync(string deviceId, string transferId, string fileId, Stream body, CancellationToken ct)
    {
        if (Find(deviceId, transferId, TransferDirection.Incoming) is not { } t || t.Files.FirstOrDefault(f => f.Info.FileId == fileId) is not { } f)
            return "NOT_FOUND";
        if (!t.IsActive || f.PartPath != null) return "NOT_FOUND";
        SetState(t, TransferState.Transferring);

        string part;
        try
        {
            var target = FileNames.Inside(SaveRoot, f.SafeRelative!);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            part = $"{target}.{t.Id[..Math.Min(8, t.Id.Length)]}.part";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(t, "FOLDER_NOT_WRITABLE"); }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct, t.Cts.Token);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long written = 0;
        try
        {
            await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                while (true)
                {
                    int n;
                    try { n = await body.ReadAsync(buffer.AsMemory(0, BufferSize), cts.Token); }
                    catch (IOException) { throw new ConnectionLost(); }
                    if (n == 0) break;
                    written += n;
                    if (written > f.Info.Size) throw new SizeMismatch();
                    hash.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), cts.Token);
                    t.Add(n);
                }
            }
            if (written != f.Info.Size) throw new SizeMismatch();
            f.PartPath = part;
            f.Sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
            return null;
        }
        catch (Exception e)
        {
            TryDelete(part);
            return Fail(t, e switch
            {
                _ when t.Cts.IsCancellationRequested => "CANCELLED",
                SizeMismatch => "SIZE_MISMATCH",
                ConnectionLost or OperationCanceledException => "CONNECTION_LOST",
                IOException io when IsDiskFull(io) => "DISK_FULL",
                IOException or UnauthorizedAccessException => "FOLDER_NOT_WRITABLE",
                _ => throw e.Rethrow(),
            });
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    // ---- PC to phone ----

    /// <summary>Builds an outgoing transfer from files and folders (a folder keeps its structure, SPEC section 9).</summary>
    public Transfer? CreateOutgoing(string deviceId, IEnumerable<string> paths)
    {
        var files = new List<(string, string)>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        foreach (var p in paths)
        {
            if (File.Exists(p)) files.Add((p, Path.GetFileName(p)));
            else if (Directory.Exists(p))
            {
                var dir = new DirectoryInfo(p);
                foreach (var fi in dir.EnumerateFiles("*", options))
                    files.Add((fi.FullName, Path.Combine(dir.Name, Path.GetRelativePath(dir.FullName, fi.FullName))));
            }
            if (files.Count > MaxFiles) break;
        }
        return CreateOutgoing(deviceId, files);
    }

    /// <summary>Files with the relative path each gets on the phone (History's Send again keeps the folder structure). Missing files are skipped.</summary>
    public Transfer? CreateOutgoing(string deviceId, IEnumerable<(string Path, string Relative)> files)
    {
        var list = new List<TransferFile>();
        foreach (var (path, relative) in files)
        {
            if (list.Count == MaxFiles) break;
            if (!File.Exists(path)) continue;
            list.Add(new(new TransferFileInfo($"f{list.Count + 1}", relative.Replace('\\', '/'), new FileInfo(path).Length, FileNames.MimeOf(path)), path));
        }
        if (list.Count == 0) return null;
        var t = new Transfer(Guid.NewGuid().ToString(), deviceId, TransferDirection.Outgoing, list);
        Add(t);
        return t;
    }

    public static TransferOfferData OfferOf(Transfer t) => new(t.Id, t.Files.Select(f => f.Info).ToArray());

    /// <summary>For <c>GET /v1/transfers/{id}/files/{fileId}</c>: the file, if this device may download it now.</summary>
    public (Transfer, TransferFile)? FindOutgoing(string deviceId, string transferId, string fileId) =>
        Find(deviceId, transferId, TransferDirection.Outgoing) is { IsActive: true } t && t.Files.FirstOrDefault(f => f.Info.FileId == fileId) is { } f
            ? (t, f) : null;

    /// <summary>Streams one file to the phone, hashing as it goes. Null when all bytes were written.</summary>
    public async Task<string?> SendFileAsync(Transfer t, TransferFile f, Stream output, CancellationToken ct)
    {
        SetState(t, TransferState.Transferring);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct, t.Cts.Token);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            await using var file = new FileStream(f.SourcePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length != f.Info.Size) return Fail(t, "SOURCE_CHANGED");
            long sent = 0;
            int n;
            while (sent < f.Info.Size && (n = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(BufferSize, f.Info.Size - sent)), cts.Token)) > 0)
            {
                hash.AppendData(buffer, 0, n);
                try { await output.WriteAsync(buffer.AsMemory(0, n), cts.Token); }
                catch (IOException) { throw new ConnectionLost(); }
                sent += n;
                t.Add(n);
            }
            if (sent != f.Info.Size) return Fail(t, "SOURCE_CHANGED");
            f.Sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
            return null;
        }
        catch (Exception e)
        {
            return Fail(t, e switch
            {
                _ when t.Cts.IsCancellationRequested => "CANCELLED",
                ConnectionLost or OperationCanceledException => "CONNECTION_LOST",
                FileNotFoundException or DirectoryNotFoundException => "SOURCE_MISSING",
                IOException or UnauthorizedAccessException => "SOURCE_MISSING",
                _ => throw e.Rethrow(),
            });
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    // ---- Both directions ----

    /// <summary>
    /// <c>POST /v1/transfers/{id}/complete</c>: the receiver's hashes. Incoming: the phone sent them, we check our own and rename.
    /// Outgoing: the phone hashed what it saved, we check what we read. Null when everything matched.
    /// </summary>
    public string? Complete(string deviceId, string transferId, FileHash[]? hashes)
    {
        if (_all.TryGetValue(transferId, out var t) is false || t.DeviceId != deviceId || !t.IsActive) return "NOT_FOUND";
        var given = (hashes ?? []).ToDictionary(h => h.FileId, h => h.Sha256?.ToLowerInvariant(), StringComparer.Ordinal);
        foreach (var f in t.Files)
        {
            if (f.Done) continue;
            if (!given.TryGetValue(f.Info.FileId, out var h)) continue; // a later complete may finish it
            if (f.Sha256 == null || h != f.Sha256)
            {
                if (t.Direction == TransferDirection.Incoming) foreach (var x in t.Files) TryDelete(x.PartPath);
                return Fail(t, "HASH_MISMATCH");
            }
        }
        if (t.Direction == TransferDirection.Incoming)
        {
            try
            {
                foreach (var f in t.Files.Where(f => !f.Done && given.ContainsKey(f.Info.FileId)))
                {
                    var target = FileNames.Unique(FileNames.Inside(SaveRoot, f.SafeRelative!));
                    File.Move(f.PartPath!, target);
                    f.SavedPath = target;
                    f.Done = true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(t, "FOLDER_NOT_WRITABLE"); }
        }
        else
        {
            foreach (var f in t.Files.Where(f => given.ContainsKey(f.Info.FileId))) f.Done = true;
        }
        if (t.Files.All(f => f.Done)) SetState(t, TransferState.Done);
        return null;
    }

    /// <summary>The user cancelled here. Returns the transfer so the caller can tell the phone.</summary>
    public Transfer? Cancel(string transferId)
    {
        if (!_all.TryGetValue(transferId, out var t) || !t.IsActive) return null;
        End(t, TransferState.Cancelled, "CANCELLED", here: true);
        return t;
    }

    /// <summary>The phone sent <c>transfer.cancel</c>, <c>transfer.failed</c> or <c>transfer.reject</c>.</summary>
    public void RemoteEnded(string deviceId, string transferId, bool cancelled, string? code)
    {
        if (_all.TryGetValue(transferId, out var t) && t.DeviceId == deviceId && t.IsActive)
            End(t, cancelled ? TransferState.Cancelled : TransferState.Failed, code ?? "FAILED");
    }

    /// <summary>The phone went away: nothing in flight for it can finish (resume arrives in M6).</summary>
    public void DeviceOffline(string deviceId)
    {
        foreach (var t in _all.Values.Where(t => t.DeviceId == deviceId && t.IsActive)) End(t, TransferState.Failed, "CONNECTION_LOST");
    }

    /// <summary>Forgets one finished transfer (Remove from history on a Recent row).</summary>
    public void Forget(string transferId)
    {
        if (_all.TryGetValue(transferId, out var t) && !t.IsActive && _all.TryRemove(transferId, out _)) Changed?.Invoke();
    }

    /// <summary>Forgets finished transfers (the Recent list's Clear). History keeps its own copy.</summary>
    public void ClearFinished()
    {
        foreach (var t in _all.Values.Where(t => !t.IsActive)) _all.TryRemove(t.Id, out _);
        Changed?.Invoke();
    }

    void End(Transfer t, TransferState state, string code, bool here = false)
    {
        t.Cts.Cancel();
        if (t.Direction == TransferDirection.Incoming) foreach (var f in t.Files.Where(f => !f.Done)) TryDelete(f.PartPath);
        t.ErrorCode = state == TransferState.Cancelled ? null : code;
        SetState(t, state);
        if (here) EndedHere?.Invoke(t);
    }

    string Fail(Transfer t, string code)
    {
        if (t.IsActive) End(t, code == "CANCELLED" ? TransferState.Cancelled : TransferState.Failed, code, here: true);
        return code;
    }

    void Add(Transfer t)
    {
        _all[t.Id] = t;
        Changed?.Invoke();
    }

    void SetState(Transfer t, TransferState s)
    {
        if (t.State == s) return;
        t.State = s;
        Changed?.Invoke();
        if (!t.IsActive) Finished?.Invoke(t);
    }

    Transfer? Find(string deviceId, string transferId, TransferDirection d) =>
        _all.TryGetValue(transferId, out var t) && t.DeviceId == deviceId && t.Direction == d ? t : null;

    static bool IsId(string? id) => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // ERROR_HANDLE_DISK_FULL (0x27) and ERROR_DISK_FULL (0x70)
    static bool IsDiskFull(IOException e) => (e.HResult & 0xFFFF) is 0x27 or 0x70;

    static void TryDelete(string? path)
    {
        if (path == null) return;
        try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    sealed class ConnectionLost : Exception;
    sealed class SizeMismatch : Exception;
}

static class ExceptionExtensions
{
    /// <summary>Rethrows unexpected exceptions from a switch expression, keeping the stack.</summary>
    public static Exception Rethrow(this Exception e)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
        return e;
    }
}
