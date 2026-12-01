using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

internal sealed class BotModelConnection : IDisposable
{
    internal const int Port = 18744;
    internal static string AddressOverride;
    private static readonly byte[] Probe = Encoding.ASCII.GetBytes("IMAGINEER_BOT_1");
    private readonly CancellationTokenSource lifetime = new();
    private readonly IPAddress manualAddress;
    private IPAddress address;
    private IPAddress lastKnownAddress;
    private Task<IPAddress> discovery;
    private float retryAt;

    internal BotModelConnection()
    {
        if (IPAddress.TryParse(AddressOverride, out var manual) && manual.AddressFamily == AddressFamily.InterNetwork)
            address = lastKnownAddress = manualAddress = manual;
    }

    internal bool Available => address != null && Time.realtimeSinceStartup >= retryAt;

    internal void Tick()
    {
        if (discovery != null && discovery.IsCompleted)
        {
            var found = discovery.Status == TaskStatus.RanToCompletion ? discovery.Result : null;
            address = found ?? manualAddress;
            if (found != null)
            {
                lastKnownAddress = found;
                retryAt = 0f;
            }
            discovery = null;
        }
        if (address == null && discovery == null && Time.realtimeSinceStartup >= retryAt)
        {
            retryAt = Time.realtimeSinceStartup + 2f;
            discovery = Discover(lifetime.Token);
        }
    }

    internal void Retry()
    {
        address = null;
        retryAt = Time.realtimeSinceStartup + 2f;
    }

    internal Task<string> Ask(string kind, string prompt, int timeoutMs)
    {
        if (!Available) return Task.FromResult<string>(null);
        return Send(address, kind, prompt, timeoutMs);
    }

    internal void Report(string kind, string message)
    {
        if (lastKnownAddress != null) _ = Send(lastKnownAddress, kind, message, 1000);
    }

    private Task<string> Send(IPAddress target, string kind, string prompt, int timeoutMs)
    {
        string json = JsonUtility.ToJson(new Request { kind = kind, prompt = prompt }) + "\n";
        return Exchange(target, Encoding.UTF8.GetBytes(json), timeoutMs, lifetime.Token);
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
    }

    [Serializable]
    private sealed class Request { public string kind, prompt; }

    private static async Task<IPAddress> Discover(CancellationToken token)
    {
        try
        {
            using var udp = new UdpClient { EnableBroadcast = true };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(650);
            using var stop = timeout.Token.Register(udp.Close);
            foreach (var target in GameNetworkManager.GetBroadcastAddresses())
            {
                try { await udp.SendAsync(Probe, Probe.Length, new IPEndPoint(target, Port)).ConfigureAwait(false); }
                catch (SocketException) { }
            }
            while (!timeout.IsCancellationRequested)
            {
                var reply = await udp.ReceiveAsync().ConfigureAwait(false);
                if (reply.RemoteEndPoint.Port == Port && Encoding.ASCII.GetString(reply.Buffer) == "IMAGINEER_BOT_1")
                    return reply.RemoteEndPoint.Address;
            }
        }
        catch (Exception e) when (e is SocketException || e is ObjectDisposedException) { }
        return null;
    }

    private static async Task<string> Exchange(IPAddress ip, byte[] payload, int timeoutMs, CancellationToken token)
    {
        try
        {
            using var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(timeoutMs);
            using var stop = timeout.Token.Register(tcp.Close);
            await tcp.ConnectAsync(ip, Port).ConfigureAwait(false);
            using var stream = tcp.GetStream();
            await stream.WriteAsync(payload, 0, payload.Length, timeout.Token).ConfigureAwait(false);

            byte[] buffer = new byte[512];
            int used = 0;
            while (used < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer, used, buffer.Length - used, timeout.Token).ConfigureAwait(false);
                if (read == 0) return null;
                int newline = Array.IndexOf(buffer, (byte)'\n', used, read);
                if (newline >= 0)
                {
                    string reply = Encoding.UTF8.GetString(buffer, 0, newline);
                    return reply.StartsWith("OK ", StringComparison.Ordinal) ? reply.Substring(3).Trim() : null;
                }
                used += read;
            }
        }
        catch (Exception e) when (e is SocketException || e is IOException || e is ObjectDisposedException ||
                                  e is OperationCanceledException || e is InvalidOperationException) { }
        return null;
    }
}
