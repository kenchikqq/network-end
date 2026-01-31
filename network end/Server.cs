using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace networ1._1;

public static class Server
{
    private const int TcpPort = 8080;
    private const int UdpPort = 8081;
    private const int HttpPort = 8082;
    private static readonly ConcurrentDictionary<Stream, string> StreamToName = new();
    private static readonly ConcurrentDictionary<string, IPEndPoint> NameToUdp = new();
    private static long _totalMessages;

    public static void Run()
    {
        var tcpThread = new Thread(TcpLoop) { IsBackground = true };
        var udpThread = new Thread(UdpLoop) { IsBackground = true };
        var httpThread = new Thread(HttpLoop) { IsBackground = true };
        tcpThread.Start();
        udpThread.Start();
        httpThread.Start();
    }

    private static void TcpLoop()
    {
        TcpListener listener = new TcpListener(IPAddress.Any, TcpPort);
        listener.Start();

        while (true)
        {
            TcpClient client = listener.AcceptTcpClient();
            NetworkStream stream = client.GetStream();

            var thread = new Thread(() => HandleClient(stream))
            {
                IsBackground = true
            };
            thread.Start();
        }
    }

    private static void HandleClient(Stream stream)
    {
        string? name = null;
        try
        {
            name = MessageHelper.ReceiveMessage(stream);
            if (string.IsNullOrEmpty(name)) return;
            StreamToName[stream] = name;

            while (true)
            {
                string? msg = MessageHelper.ReceiveMessage(stream);
                if (msg == null) break;

                System.Threading.Interlocked.Increment(ref _totalMessages);
                foreach (var s in StreamToName.Keys.ToList())
                {
                    if (s == stream) continue;
                    try
                    {
                        MessageHelper.SendMessage(s, msg);
                    }
                    catch { StreamToName.TryRemove(s, out _); }
                }
            }
        }
        catch { }
        finally
        {
            if (name != null)
            {
                StreamToName.TryRemove(stream, out _);
                NameToUdp.TryRemove(name, out _);
                BroadcastUdp($"{name} OFFLINE", null);
            }
            stream.Close();
        }
    }

    private static void UdpLoop()
    {
        using var udp = new UdpClient(UdpPort);
        var buffer = new byte[1024];

        while (true)
        {
            try
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] received = udp.Receive(ref from);
                string name = Encoding.UTF8.GetString(received).Trim();
                if (string.IsNullOrEmpty(name)) continue;

                NameToUdp[name] = from;
                SendOnlineListTo(from, name);
                BroadcastUdp($"{name} ONLINE", from);
            }
            catch { }
        }
    }

    private static void SendOnlineListTo(IPEndPoint target, string exceptName)
    {
        var list = NameToUdp.Keys.Where(n => n != exceptName).ToList();
        string payload = "LIST:" + string.Join(",", list);
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(payload);
            using var sender = new UdpClient();
            sender.Send(data, data.Length, target);
        }
        catch { }
    }

    private static void BroadcastUdp(string message, IPEndPoint? except)
    {
        byte[] data = Encoding.UTF8.GetBytes(message);
        foreach (var ep in NameToUdp.Values.ToList())
        {
            if (except != null && ep.Equals(except)) continue;
            try
            {
                using var sender = new UdpClient();
                sender.Send(data, data.Length, ep);
            }
            catch { }
        }
    }

    private static void HttpLoop()
    {
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{HttpPort}/");
        listener.Prefixes.Add($"http://127.0.0.1:{HttpPort}/");
        listener.Start();

        while (true)
        {
            try
            {
                var context = listener.GetContext();
                var request = context.Request;
                var response = context.Response;

                string json;
                if (request.Url?.AbsolutePath == "/api/users" && request.HttpMethod == "GET")
                {
                    var users = StreamToName.Values.ToList();
                    json = JsonSerializer.Serialize(new { users });
                }
                else if (request.Url?.AbsolutePath == "/api/stats" && request.HttpMethod == "GET")
                {
                    json = JsonSerializer.Serialize(new
                    {
                        connectedUsers = StreamToName.Count,
                        totalMessages = _totalMessages
                    });
                }
                else
                {
                    response.StatusCode = 404;
                    response.Close();
                    continue;
                }

                byte[] buffer = Encoding.UTF8.GetBytes(json);
                response.ContentType = "application/json; charset=utf-8";
                response.ContentLength64 = buffer.Length;
                response.OutputStream.Write(buffer, 0, buffer.Length);
                response.Close();
            }
            catch { }
        }
    }
}
