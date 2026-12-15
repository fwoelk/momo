using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

/// <summary>
/// Minimal local HTTP server for tests: records every request and answers with a canned response.
/// </summary>
sealed class FakeHttpServer : IDisposable
{
    public class Request
    {
        public string Method;
        public string Path;
        public string Authorization;
        public string ContentType;
        public System.Collections.Specialized.NameValueCollection Headers;
        public byte[] Body;
        public string BodyText => Encoding.UTF8.GetString(Body);
    }

    public string Url { get; }
    public int StatusCode = 200;
    public string ResponseBody = "{}";
    /// <summary>If set, sent instead of <see cref="ResponseBody"/>, with <see cref="ResponseContentType"/>.</summary>
    public byte[] ResponseData;
    public string ResponseContentType = "application/json";
    /// <summary>Milliseconds before the response is sent.</summary>
    public int ResponseDelayMs;
    /// <summary>
    /// If set, the response is sent in these parts instead of <see cref="ResponseBody"/>, <see cref="PartDelayMs"/>
    /// apart, like a stream that arrives while it is generated.
    /// </summary>
    public string[] ResponseParts;
    public int PartDelayMs = 300;
    /// <summary>If not negative, the connection is broken after this many of <see cref="ResponseParts"/>.</summary>
    public int AbortAfterParts = -1;
    /// <summary>Response bodies for single paths, sent instead of <see cref="ResponseBody"/>.</summary>
    public readonly Dictionary<string, string> ResponseBodies = new Dictionary<string, string>();
    public readonly List<Request> Requests = new List<Request>();

    readonly HttpListener listener = new HttpListener();

    public FakeHttpServer()
    {
        Url = $"http://127.0.0.1:{FreePort()}";
        listener.Prefixes.Add(Url + "/");
        listener.Start();
        Serve();
    }

    public Request LastRequest => Requests[Requests.Count - 1];

    public void Dispose() => listener.Close();

    async void Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception)
            {
                return; // listener was closed
            }

            using var body = new MemoryStream();
            context.Request.InputStream.CopyTo(body);
            Requests.Add(new Request
            {
                Method = context.Request.HttpMethod,
                Path = context.Request.Url.AbsolutePath,
                Authorization = context.Request.Headers["Authorization"],
                ContentType = context.Request.ContentType,
                Headers = context.Request.Headers,
                Body = body.ToArray(),
            });

            var forPath = ResponseBodies.TryGetValue(context.Request.Url.AbsolutePath, out var pathBody) ? pathBody : null;
            var response = forPath != null ? Encoding.UTF8.GetBytes(forPath) : ResponseData ?? Encoding.UTF8.GetBytes(ResponseBody);
            // While a request is answered, its client may go away, e.g. a speech that was stopped, or the test may end
            // and close the listener.
            try
            {
                if (ResponseDelayMs > 0)
                    await Task.Delay(ResponseDelayMs);
                context.Response.StatusCode = StatusCode;
                context.Response.ContentType = ResponseContentType;
                if (forPath == null && ResponseParts != null)
                {
                    context.Response.SendChunked = true;
                    for (var i = 0; i < ResponseParts.Length; i++)
                    {
                        if (i > 0)
                            await Task.Delay(PartDelayMs);
                        if (i == AbortAfterParts)
                        {
                            context.Response.Abort();
                            break;
                        }
                        var part = Encoding.UTF8.GetBytes(ResponseParts[i]);
                        try
                        {
                            context.Response.OutputStream.Write(part, 0, part.Length);
                            context.Response.OutputStream.Flush();
                        }
                        catch (Exception)
                        {
                            break;   // the client went away, or the listener was closed
                        }
                    }
                }
                else
                    context.Response.OutputStream.Write(response, 0, response.Length);
                if (forPath != null || ResponseParts == null || AbortAfterParts < 0 || AbortAfterParts >= ResponseParts.Length)
                    context.Response.Close();
            }
            catch (Exception) when (!listener.IsListening)
            {
                return;
            }
            catch (Exception e) when (e is ObjectDisposedException || e is HttpListenerException || e is IOException)
            {
                // the client went away
            }
        }
    }

    static int FreePort()
    {
        var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }
}
