using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// In-app loopback HTTP-to-HTTPS bridge for Headset Browser workspace HTML items in Wi-Fi mode (#339, #404).
/// Android WebView cannot trust an app-local CA file without system installation or cleartext LAN permissions; this
/// bridge binds strictly to <c>127.0.0.1</c> on an ephemeral port and forwards only <c>GET</c>/<c>HEAD</c> requests
/// under <c>/xrclaw/workspace/web/</c> to the XR Claw Server over HTTPS verified by <see cref="XrClawTlsTrust"/>.
/// </summary>
public sealed class WorkspaceWebLoopbackBridge : IDisposable
{
    /// <summary>Only request paths starting with this prefix are forwarded to the upstream gateway.</summary>
    public const string AllowedPathPrefix = "/xrclaw/workspace/web/";
    const int MaxHeaderBytes = 16384;
    const int UpstreamTimeoutMs = 15000;

    readonly Func<string> upstreamBaseUrl;
    readonly Func<XrClawTlsTrust> tlsTrust;
    readonly TcpListener listener;
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    int disposed;

    /// <summary>Ephemeral loopback TCP port this bridge is listening on.</summary>
    public int Port { get; }

    /// <summary>Loopback HTTP base URL (<c>http://127.0.0.1:&lt;port&gt;</c>).</summary>
    public string LoopbackBaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>Starts a loopback HTTP bridge bound strictly to <c>127.0.0.1</c>.</summary>
    /// <param name="upstreamBaseUrl">Gateway HTTPS base URL provider (e.g. <c>https://192.168.1.20:18443/openclaw</c>).</param>
    /// <param name="tlsTrust">Optional TLS trust store provider; defaults to <see cref="XrClawTlsTrust.Current"/>.</param>
    public WorkspaceWebLoopbackBridge(Func<string> upstreamBaseUrl, Func<XrClawTlsTrust> tlsTrust = null)
    {
        this.upstreamBaseUrl = upstreamBaseUrl ?? throw new ArgumentNullException(nameof(upstreamBaseUrl));
        this.tlsTrust = tlsTrust ?? (() => XrClawTlsTrust.Current);

        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Application.quitting += Dispose;
        _ = Task.Run(AcceptLoopAsync);
    }

    async Task AcceptLoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync();
            }
            catch
            {
                return;
            }
            _ = Task.Run(() => HandleClientAsync(client));
        }
    }

    async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var clientStream = client.GetStream();
                using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                reqCts.CancelAfter(UpstreamTimeoutMs);

                var headerRead = await ReadHttpHeadersAsync(clientStream, reqCts.Token);
                if (string.IsNullOrEmpty(headerRead.headerText))
                    return;

                var firstLineEnd = headerRead.headerText.IndexOf("\r\n", StringComparison.Ordinal);
                var requestLine = firstLineEnd >= 0 ? headerRead.headerText.Substring(0, firstLineEnd) : headerRead.headerText;
                var parts = requestLine.Split(' ');
                if (parts.Length < 2)
                {
                    await WriteSimpleResponseAsync(clientStream, 400, "Bad Request", "Bad Request", reqCts.Token);
                    return;
                }

                var method = parts[0].ToUpperInvariant();
                var rawTarget = parts[1];

                if ((method != "GET" && method != "HEAD") || !IsAllowedWorkspaceWebTarget(rawTarget, out var rawPath, out var rawQuery))
                {
                    await WriteSimpleResponseAsync(clientStream, 403, "Forbidden", "Forbidden", reqCts.Token);
                    return;
                }

                await ForwardToUpstreamAsync(clientStream, method, rawPath, rawQuery, reqCts.Token);
            }
            catch
            {
                // Client disconnected or bridge is shutting down.
            }
        }
    }

    /// <summary>
    /// Validates that <paramref name="rawTarget"/> is a safe <c>/xrclaw/workspace/web/...</c> path with no path traversal
    /// or control characters.
    /// </summary>
    internal static bool IsAllowedWorkspaceWebTarget(string rawTarget, out string rawPath, out string rawQuery)
    {
        rawPath = null;
        rawQuery = "";
        if (string.IsNullOrEmpty(rawTarget))
            return false;

        if (rawTarget.IndexOf('\r') >= 0 || rawTarget.IndexOf('\n') >= 0 || rawTarget.IndexOf('\0') >= 0)
            return false;

        var queryIdx = rawTarget.IndexOf('?');
        if (queryIdx >= 0)
        {
            rawPath = rawTarget.Substring(0, queryIdx);
            rawQuery = rawTarget.Substring(queryIdx);
        }
        else
        {
            rawPath = rawTarget;
        }

        if (!rawPath.StartsWith(AllowedPathPrefix, StringComparison.Ordinal) || rawPath.Length <= AllowedPathPrefix.Length)
            return false;

        if (ContainsTraversalOrUnsafeChars(rawPath))
            return false;

        // Decode iteratively to reject single- and multi-encoded traversal sequences (%2e%2e, %252e%252e, %5c, %00).
        var decoded = rawPath;
        for (var i = 0; i < 3; i++)
        {
            string next;
            try
            {
                next = Uri.UnescapeDataString(decoded);
            }
            catch
            {
                return false;
            }
            if (next == decoded)
                break;
            decoded = next;
            if (!decoded.StartsWith(AllowedPathPrefix, StringComparison.Ordinal) || ContainsTraversalOrUnsafeChars(decoded))
                return false;
        }

        return true;
    }

    static bool ContainsTraversalOrUnsafeChars(string path)
    {
        if (path.IndexOf('\\') >= 0 || path.IndexOf('\0') >= 0)
            return true;
        var segments = path.Split('/');
        foreach (var seg in segments)
        {
            if (seg == ".." || seg == ".")
                return true;
        }
        return false;
    }

    async Task ForwardToUpstreamAsync(NetworkStream clientStream, string method, string rawPath, string rawQuery, CancellationToken cancel)
    {
        var normalizedBase = WorkspaceHttpClient.NormalizeBaseUrl(upstreamBaseUrl());
        if (!Uri.TryCreate(normalizedBase, UriKind.Absolute, out var upstreamUri) ||
            !string.Equals(upstreamUri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            await WriteSimpleResponseAsync(clientStream, 502, "Bad Gateway", "Invalid upstream HTTPS URL", cancel);
            return;
        }

        var trust = tlsTrust() ?? XrClawTlsTrust.None;
        var basePath = upstreamUri.AbsolutePath.TrimEnd('/');
        var upstreamTarget = basePath + rawPath + rawQuery;
        var hostHeader = upstreamUri.IsDefaultPort ? upstreamUri.Host : $"{upstreamUri.Host}:{upstreamUri.Port}";

        try
        {
            using var tcp = new TcpClient();
            using (cancel.Register(() => tcp.Close()))
                await tcp.ConnectAsync(upstreamUri.Host, upstreamUri.Port);
            cancel.ThrowIfCancellationRequested();

            using var ssl = new SslStream(tcp.GetStream(), false, trust.CreateRemoteCertificateValidationCallback(upstreamUri));
            using (cancel.Register(() => ssl.Close()))
                await ssl.AuthenticateAsClientAsync(upstreamUri.Host);
            cancel.ThrowIfCancellationRequested();

            var reqText =
                $"{method} {upstreamTarget} HTTP/1.1\r\n" +
                $"Host: {hostHeader}\r\n" +
                "Accept-Encoding: identity\r\n" +
                "Connection: close\r\n\r\n";
            var reqBytes = Encoding.ASCII.GetBytes(reqText);
            await ssl.WriteAsync(reqBytes, 0, reqBytes.Length, cancel);
            await ssl.FlushAsync(cancel);

            var respHeaders = await ReadHttpHeadersAsync(ssl, cancel);
            if (string.IsNullOrEmpty(respHeaders.headerText))
            {
                await WriteSimpleResponseAsync(clientStream, 502, "Bad Gateway", "Empty upstream response", cancel);
                return;
            }

            ParseResponseHeaders(respHeaders.headerText, out var statusCode, out var reasonPhrase, out var headers);
            var isHead = method == "HEAD";
            var hasNoBody = isHead || statusCode == 204 || statusCode == 304;

            byte[] bodyBytes;
            if (hasNoBody)
            {
                bodyBytes = Array.Empty<byte>();
            }
            else if (headers.TryGetValue("transfer-encoding", out var te) &&
                     te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bodyBytes = await ReadChunkedBodyAsync(ssl, respHeaders.leftover, cancel);
            }
            else if (headers.TryGetValue("content-length", out var clStr) &&
                     int.TryParse(clStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var contentLength) &&
                     contentLength >= 0)
            {
                bodyBytes = await ReadFixedLengthBodyAsync(ssl, respHeaders.leftover, contentLength, cancel);
            }
            else
            {
                bodyBytes = await ReadUntilEofAsync(ssl, respHeaders.leftover, cancel);
            }

            var sb = new StringBuilder();
            sb.Append($"HTTP/1.1 {statusCode} {reasonPhrase}\r\n");
            if (headers.TryGetValue("content-type", out var contentType) && !string.IsNullOrEmpty(contentType))
                sb.Append($"Content-Type: {contentType}\r\n");
            if (headers.TryGetValue("cache-control", out var cacheControl) && !string.IsNullOrEmpty(cacheControl))
                sb.Append($"Cache-Control: {cacheControl}\r\n");
            if (headers.TryGetValue("etag", out var etag) && !string.IsNullOrEmpty(etag))
                sb.Append($"ETag: {etag}\r\n");
            if (headers.TryGetValue("last-modified", out var lastMod) && !string.IsNullOrEmpty(lastMod))
                sb.Append($"Last-Modified: {lastMod}\r\n");

            if (isHead && headers.TryGetValue("content-length", out var headCl) && !string.IsNullOrEmpty(headCl))
                sb.Append($"Content-Length: {headCl}\r\n");
            else
                sb.Append($"Content-Length: {bodyBytes.Length}\r\n");

            sb.Append("Connection: close\r\n\r\n");

            var outHeaderBytes = Encoding.ASCII.GetBytes(sb.ToString());
            await clientStream.WriteAsync(outHeaderBytes, 0, outHeaderBytes.Length, cancel);
            if (!hasNoBody && bodyBytes.Length > 0)
                await clientStream.WriteAsync(bodyBytes, 0, bodyBytes.Length, cancel);
            await clientStream.FlushAsync(cancel);
        }
        catch (Exception e)
        {
            AppLog.Warn($"WorkspaceWebLoopbackBridge: upstream HTTPS request failed for {rawPath}: {e.Message}");
            try
            {
                await WriteSimpleResponseAsync(clientStream, 502, "Bad Gateway", "Bad Gateway", cancel);
            }
            catch
            {
            }
        }
    }

    static void ParseResponseHeaders(
        string headerText,
        out int statusCode,
        out string reasonPhrase,
        out Dictionary<string, string> headers)
    {
        statusCode = 502;
        reasonPhrase = "Bad Gateway";
        headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
            return;

        var statusParts = lines[0].Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
        if (statusParts.Length >= 2 && int.TryParse(statusParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            statusCode = parsed;
            reasonPhrase = statusParts.Length >= 3 ? statusParts[2] : "OK";
        }

        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0)
                continue;
            var name = lines[i].Substring(0, colon).Trim();
            var value = lines[i].Substring(colon + 1).Trim();
            headers[name] = value;
        }
    }

    static async Task<(string headerText, byte[] leftover)> ReadHttpHeadersAsync(Stream stream, CancellationToken cancel)
    {
        using var ms = new MemoryStream();
        var buf = new byte[4096];
        while (ms.Length < MaxHeaderBytes)
        {
            var n = await stream.ReadAsync(buf, 0, buf.Length, cancel);
            if (n <= 0)
                return ("", Array.Empty<byte>());
            ms.Write(buf, 0, n);

            var data = ms.GetBuffer();
            var len = (int)ms.Length;
            var endIdx = FindHeaderTerminator(data, len);
            if (endIdx >= 0)
            {
                var headerText = Encoding.ASCII.GetString(data, 0, endIdx);
                var bodyStart = endIdx + 4;
                var leftoverLen = len - bodyStart;
                var leftover = new byte[leftoverLen];
                if (leftoverLen > 0)
                    Buffer.BlockCopy(data, bodyStart, leftover, 0, leftoverLen);
                return (headerText, leftover);
            }
        }
        throw new IOException("HTTP headers exceeded limit.");
    }

    static int FindHeaderTerminator(byte[] data, int len)
    {
        for (var i = 0; i <= len - 4; i++)
        {
            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    static async Task<byte[]> ReadFixedLengthBodyAsync(Stream stream, byte[] leftover, int contentLength, CancellationToken cancel)
    {
        var result = new byte[contentLength];
        var copied = Math.Min(leftover.Length, contentLength);
        if (copied > 0)
            Buffer.BlockCopy(leftover, 0, result, 0, copied);

        var offset = copied;
        while (offset < contentLength)
        {
            var n = await stream.ReadAsync(result, offset, contentLength - offset, cancel);
            if (n <= 0)
                break;
            offset += n;
        }

        if (offset == contentLength)
            return result;

        var truncated = new byte[offset];
        Buffer.BlockCopy(result, 0, truncated, 0, offset);
        return truncated;
    }

    static async Task<byte[]> ReadUntilEofAsync(Stream stream, byte[] leftover, CancellationToken cancel)
    {
        using var ms = new MemoryStream();
        if (leftover.Length > 0)
            ms.Write(leftover, 0, leftover.Length);
        var buf = new byte[8192];
        while (true)
        {
            var n = await stream.ReadAsync(buf, 0, buf.Length, cancel);
            if (n <= 0)
                break;
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    static async Task<byte[]> ReadChunkedBodyAsync(Stream stream, byte[] leftover, CancellationToken cancel)
    {
        var reader = new PrefixedStreamReader(stream, leftover);
        using var output = new MemoryStream();
        while (true)
        {
            var sizeLine = await reader.ReadLineAsync(cancel);
            if (sizeLine == null)
                break;
            var semi = sizeLine.IndexOf(';');
            var hex = (semi >= 0 ? sizeLine.Substring(0, semi) : sizeLine).Trim();
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var chunkSize) || chunkSize < 0)
                throw new IOException("Invalid HTTP chunk size.");
            if (chunkSize == 0)
                break;

            var chunk = await reader.ReadExactAsync(chunkSize, cancel);
            output.Write(chunk, 0, chunk.Length);
            await reader.ReadLineAsync(cancel); // trailing CRLF after chunk data
        }
        return output.ToArray();
    }

    static async Task WriteSimpleResponseAsync(Stream stream, int statusCode, string reasonPhrase, string body, CancellationToken cancel)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body ?? "");
        var header =
            $"HTTP/1.1 {statusCode} {reasonPhrase}\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Connection: close\r\n\r\n";
        var headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes, 0, headerBytes.Length, cancel);
        if (bodyBytes.Length > 0)
            await stream.WriteAsync(bodyBytes, 0, bodyBytes.Length, cancel);
        await stream.FlushAsync(cancel);
    }

    /// <summary>Stops the loopback listener and cancels any in-flight upstream connections.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        Application.quitting -= Dispose;
        try
        {
            stop.Cancel();
        }
        catch
        {
        }
        try
        {
            listener.Stop();
        }
        catch
        {
        }
        stop.Dispose();
    }

    sealed class PrefixedStreamReader
    {
        readonly Stream stream;
        byte[] buffer;
        int pos;
        int count;

        public PrefixedStreamReader(Stream stream, byte[] initial)
        {
            this.stream = stream;
            buffer = new byte[Math.Max(4096, initial.Length)];
            if (initial.Length > 0)
            {
                Buffer.BlockCopy(initial, 0, buffer, 0, initial.Length);
                count = initial.Length;
            }
        }

        async Task<int> ReadByteAsync(CancellationToken cancel)
        {
            if (pos >= count)
            {
                pos = 0;
                count = await stream.ReadAsync(buffer, 0, buffer.Length, cancel);
                if (count <= 0)
                    return -1;
            }
            return buffer[pos++];
        }

        public async Task<string> ReadLineAsync(CancellationToken cancel)
        {
            var sb = new StringBuilder();
            while (true)
            {
                var b = await ReadByteAsync(cancel);
                if (b < 0)
                    return sb.Length > 0 ? sb.ToString() : null;
                if (b == '\n')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] == '\r')
                        sb.Length--;
                    return sb.ToString();
                }
                sb.Append((char)b);
            }
        }

        public async Task<byte[]> ReadExactAsync(int length, CancellationToken cancel)
        {
            var result = new byte[length];
            var offset = 0;
            while (offset < length)
            {
                var avail = count - pos;
                if (avail > 0)
                {
                    var take = Math.Min(avail, length - offset);
                    Buffer.BlockCopy(buffer, pos, result, offset, take);
                    pos += take;
                    offset += take;
                }
                else
                {
                    var n = await stream.ReadAsync(result, offset, length - offset, cancel);
                    if (n <= 0)
                        throw new EndOfStreamException("Unexpected EOF while reading HTTP chunk.");
                    offset += n;
                }
            }
            return result;
        }
    }
}
