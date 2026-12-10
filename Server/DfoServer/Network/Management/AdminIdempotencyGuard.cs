using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace DfoServer.Network.Management;

// One instance per management listener. Admission happens AFTER authentication, before any side effect.
// Unexpired records are never evicted under pressure; in-flight records never expire.
internal sealed class AdminIdempotencyGuard(int capacity = 2048, Func<DateTimeOffset>? clock = null)
{
    const int MaximumRequestBytes = 128 * 1024;
    const int MaximumResponseBytes = 1024 * 1024;
    const int MaximumCacheBytes = 64 * 1024 * 1024;
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    readonly object gate = new();
    readonly Dictionary<Identity, Entry> entries = [];
    int reservedBytes;
    DateTimeOffset Now => clock?.Invoke() ?? DateTimeOffset.UtcNow;

    internal async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (!(HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) ||
              HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method)) ||
            !request.Headers.TryGetValue("Idempotency-Key", out var keys))
        {
            await next(context);
            return;
        }
        string key = keys.ToString();
        if (keys.Count != 1 || key.Length is < 1 or > 128 || key.Any(c => c < 32 || c > 126))
        {
            await Error(context, 400, "invalid_idempotency_key");
            return;
        }
        if (request.ContentLength is > MaximumRequestBytes)
        {
            await Error(context, 413, "request_too_large");
            return;
        }
        using var body = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int count = await request.Body.ReadAsync(buffer, context.RequestAborted);
            if (count == 0) break;
            if (body.Length + count > MaximumRequestBytes)
            {
                await Error(context, 413, "request_too_large");
                return;
            }
            body.Write(buffer, 0, count);
        }
        string hash = Convert.ToHexString(SHA256.HashData(body.GetBuffer().AsSpan(0, (int)body.Length)));
        var identity = new Identity(request.Method.ToUpperInvariant(), (request.PathBase + request.Path).Value ?? "", key);
        string query = request.QueryString.Value ?? "", contentType = request.ContentType ?? "";
        Entry? admitted = null;
        Replay? replay = null;
        string? rejection = null;
        lock (gate)
        {
            var now = Now;
            foreach (var expired in entries.Where(pair => pair.Value.Result is not null && pair.Value.ExpiresAt <= now).ToArray())
            {
                reservedBytes -= expired.Value.Result!.Body.Length;
                entries.Remove(expired.Key);
            }
            if (entries.TryGetValue(identity, out var existing))
            {
                if (existing.Hash != hash || existing.Query != query || existing.ContentType != contentType)
                    rejection = "idempotency_conflict";
                else if (existing.Result is null)
                    rejection = "idempotency_in_progress";
                else replay = existing.Result;
            }
            else if (entries.Count >= capacity || reservedBytes > MaximumCacheBytes - MaximumResponseBytes)
                rejection = "idempotency_capacity";
            else
            {
                admitted = new(hash, query, contentType);
                entries.Add(identity, admitted);
                // Reserve worst-case output BEFORE accepting a write; total retained output stays bounded.
                reservedBytes += MaximumResponseBytes;
            }
        }
        if (rejection is not null)
        {
            await Error(context, rejection == "idempotency_capacity" ? 503 : 409, rejection);
            return;
        }
        if (replay is not null)
        {
            context.Response.Headers["X-Idempotency-Replayed"] = "true";
            await Send(context, replay);
            return;
        }

        var originalBody = request.Body;
        var output = context.Response.Body;
        var aborted = context.RequestAborted;
        using var response = new LimitedResponseStream();
        Replay completed;
        try
        {
            body.Position = 0;
            request.Body = body;
            context.Response.Body = response;
            // Once admitted, finish recording even if the caller disconnects. Only transmission is cancellable.
            context.RequestAborted = CancellationToken.None;
            try
            {
                await next(context);
                completed = new(context.Response.StatusCode, context.Response.ContentType, response.ToArray());
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // A handler may have committed before throwing/cancelling. Keep a replayable failure, never reopen the key.
                Console.Error.WriteLine("[admin_idempotency_failed] " + error.GetType().Name);
                completed = new(500, "application/json; charset=utf-8",
                    Encoding.UTF8.GetBytes("{\"ok\":false,\"code\":\"idempotency_outcome_unknown\",\"error\":\"Inspect the operation before retrying with a new key\"}"));
            }
            lock (gate)
            {
                admitted!.Result = completed;
                admitted.ExpiresAt = Now + Lifetime;
                reservedBytes -= MaximumResponseBytes - completed.Body.Length;
            }
        }
        finally
        {
            request.Body = originalBody;
            context.Response.Body = output;
            context.RequestAborted = aborted;
        }
        // The result is cached before touching the network; a failed send must not invalidate it.
        await Send(context, completed);
    }

    static Task Error(HttpContext context, int status, string code)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { ok = false, code });
    }

    static async Task Send(HttpContext context, Replay replay)
    {
        context.Response.StatusCode = replay.Status;
        context.Response.ContentType = replay.ContentType;
        context.Response.ContentLength = replay.Body.Length;
        await context.Response.Body.WriteAsync(replay.Body, context.RequestAborted);
    }

    readonly record struct Identity(string Method, string Path, string Key);
    sealed record Replay(int Status, string? ContentType, byte[] Body);
    sealed class Entry(string hash, string query, string contentType)
    {
        internal string Hash { get; } = hash;
        internal string Query { get; } = query;
        internal string ContentType { get; } = contentType;
        internal Replay? Result { get; set; }
        internal DateTimeOffset ExpiresAt { get; set; }
    }

    sealed class LimitedResponseStream : MemoryStream
    {
        void Check(int count)
        {
            if (Position + count > MaximumResponseBytes) throw new IOException("Management response exceeds idempotency buffer limit");
        }
        public override void Write(byte[] buffer, int offset, int count) { Check(count); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Check(buffer.Length); base.Write(buffer); }
        public override void WriteByte(byte value) { Check(1); base.WriteByte(value); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        { Check(count); return base.WriteAsync(buffer, offset, count, cancellationToken); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { Check(buffer.Length); return base.WriteAsync(buffer, cancellationToken); }
        public override void SetLength(long value)
        {
            if (value > MaximumResponseBytes) throw new IOException("Management response exceeds idempotency buffer limit");
            base.SetLength(value);
        }
    }
}
