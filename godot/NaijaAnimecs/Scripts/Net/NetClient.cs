using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Naija.Net
{
    /// <summary>
    /// Line-delimited JSON over TCP (optionally TLS) to NaijaServer. A background thread reads; the game polls
    /// <see cref="Poll"/> from the main thread, so no Godot call ever happens off-thread.
    /// </summary>
    public sealed class NetClient
    {
        readonly ConcurrentQueue<JsonObject> inbox = new();
        TcpClient tcp; Stream stream; readonly object wlock = new(); volatile bool alive;
        public string Address { get; private set; }
        public bool Connected => alive;

        /// <summary>Connects in the background. `address` is host:port, or tls://host:port for an encrypted server.</summary>
        public void Connect(string address, Action<string> done)
        {
            Close();
            Address = address;
            Task.Run(() =>
            {
                try
                {
                    bool tls = address.StartsWith("tls://", StringComparison.OrdinalIgnoreCase);
                    var a = tls ? address.Substring(6) : address;
                    int i = a.LastIndexOf(':'); string host = i > 0 ? a.Substring(0, i) : a; int port = i > 0 ? int.Parse(a.Substring(i + 1)) : 7777;
                    var c = new TcpClient { NoDelay = true, ReceiveTimeout = 0 };
                    if (!c.ConnectAsync(host, port).Wait(6000)) throw new IOException("Server did not answer");
                    Stream s = c.GetStream();
                    if (tls) { var ssl = new SslStream(s); ssl.AuthenticateAsClient(host); s = ssl; }
                    tcp = c; stream = s; alive = true;
                    new Thread(ReadLoop) { IsBackground = true, Name = "net-read" }.Start();
                    Send(new JsonObject { ["t"] = "hello", ["v"] = 3 });
                    done?.Invoke(null);
                }
                catch (Exception e) { alive = false; done?.Invoke(e.InnerException?.Message ?? e.Message); }
            });
        }

        void ReadLoop()
        {
            var buf = new System.Collections.Generic.List<byte>(512); var one = new byte[4096];
            try
            {
                while (alive)
                {
                    int n = stream.Read(one, 0, one.Length); if (n <= 0) break;
                    for (int i = 0; i < n; i++)
                    {
                        if (one[i] != (byte)'\n') { buf.Add(one[i]); if (buf.Count > 1_000_000) throw new InvalidDataException(); continue; }
                        var line = Encoding.UTF8.GetString(buf.ToArray()); buf.Clear();
                        try { if (JsonNode.Parse(line) is JsonObject o) inbox.Enqueue(o); } catch { }
                    }
                }
            }
            catch { }
            if (alive) { alive = false; inbox.Enqueue(new JsonObject { ["t"] = "_closed" }); }
        }

        public void Send(JsonObject o)
        {
            if (!alive) return;
            try { var b = Encoding.UTF8.GetBytes(o.ToJsonString() + "\n"); lock (wlock) { stream.Write(b, 0, b.Length); stream.Flush(); } }
            catch { alive = false; inbox.Enqueue(new JsonObject { ["t"] = "_closed" }); }
        }
        public void Send(string type, params (string, JsonNode)[] kv)
        {
            var o = new JsonObject { ["t"] = type }; foreach (var (k, v) in kv) o[k] = v; Send(o);
        }

        /// <summary>Main thread: hands every queued message to `handle`.</summary>
        public void Poll(Action<JsonObject> handle)
        {
            while (inbox.TryDequeue(out var m)) handle(m);
        }

        public void Close()
        {
            alive = false;
            try { stream?.Close(); tcp?.Close(); } catch { }
            while (inbox.TryDequeue(out _)) { }
        }
    }
}
