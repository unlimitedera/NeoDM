// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace NDM.Tests;

public enum FtpTlsMode { None, Explicit, Implicit }

/// <summary>2.1.0 fixture: a small FTP server on 127.0.0.1 for tests (RETR, SIZE, MDTM, REST, EPSV and PASV, explicit and implicit TLS with a throw-away certificate, logins, a connection limit, a stall).
/// Everything is switchable so the engine can be tried against a server without REST, without SIZE, one that lies about its passive address, one that stalls and one that refuses extra connections.</summary>
public sealed class FtpServer : IDisposable
{
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly X509Certificate2? certificate;
    private int open, maxOpen;
    private readonly object gate = new();
    public int Port { get; }
    public FtpTlsMode Tls { get; }
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
    public DateTimeOffset Modified { get; set; } = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);
    public bool SupportRest { get; set; } = true;
    public bool SupportSize { get; set; } = true;
    public bool SupportMdtm { get; set; } = true;
    public bool SupportEpsv { get; set; } = true;
    public bool AdvertiseFeat { get; set; } = true;
    /// <summary>The address the server writes into a PASV answer (a client that trusts it would connect there); null = the real one.</summary>
    public string? PasvAddress { get; set; }
    public bool AllowAnonymous { get; set; } = true;
    public Dictionary<string, string> Users { get; } = new(StringComparer.Ordinal);
    /// <summary>Control connections allowed at once; one more is answered 421. 0 = no limit.</summary>
    public int MaxConnections { get; set; }
    /// <summary>After this many bytes of one data connection the server goes silent for <see cref="StallFor"/>; per-transfer decision by index (null = no stall).</summary>
    public Func<int, long?>? StallAfter { get; set; }
    public TimeSpan StallFor { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>Pause after each 16 KB block of a transfer, to keep a transfer running long enough to pause it.</summary>
    public TimeSpan BlockDelay { get; set; }
    /// <summary>The number of RETR commands seen, the offsets they started at, every command line received (passwords masked), and the passwords as received.</summary>
    public List<(string Path, long Offset)> Retrievals { get; } = new();
    public List<string> Commands { get; } = new();
    public List<string> Passwords { get; } = new();
    public List<string> UsersSeen { get; } = new();
    public int MaxOpenConnections { get { lock (gate) return maxOpen; } }
    public int Logins { get; private set; }
    private int transfers;

    public FtpServer(FtpTlsMode tls = FtpTlsMode.None, int implicitPort = 0)
    {
        Tls = tls;
        if (tls != FtpTlsMode.None)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder(); san.AddIpAddress(IPAddress.Loopback); san.AddDnsName("localhost");
            request.CertificateExtensions.Add(san.Build());
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            certificate = new X509Certificate2(created.Export(X509ContentType.Pfx));
        }
        listener = new TcpListener(IPAddress.Loopback, implicitPort); listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoopAsync);
    }

    public static byte[] MakeFile(int size, int seed = 11) { var b = new byte[size]; new Random(seed).NextBytes(b); return b; }
    public string Url(string path, string? login = null, bool secure = false) => (secure ? "ftps://" : "ftp://") + (login is null ? "" : login + "@") + "127.0.0.1:" + Port + "/" + path.TrimStart('/');
    public string[] CommandsSnapshot() { lock (gate) return Commands.ToArray(); }
    public int TransferCount => Volatile.Read(ref transfers);

    private async Task AcceptLoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false); } catch { return; }
            _ = Task.Run(() => SessionAsync(client));
        }
    }

    private async Task SessionAsync(TcpClient client)
    {
        using var _ = client;
        Stream control = client.GetStream();
        int now; lock (gate) { now = ++open; maxOpen = Math.Max(maxOpen, open); }
        try
        {
            if (Tls == FtpTlsMode.Implicit) { var ssl = new SslStream(control, false); await ssl.AuthenticateAsServerAsync(certificate!, false, SslProtocols.None, false).ConfigureAwait(false); control = ssl; }
            async Task Say(string line) { var b = Encoding.UTF8.GetBytes(line + "\r\n"); await control.WriteAsync(b, stop.Token).ConfigureAwait(false); await control.FlushAsync(stop.Token).ConfigureAwait(false); }
            if (MaxConnections > 0 && now > MaxConnections) { await Say("421 Too many connections from your address."); return; }
            await Say("220 NeoDM fixture FTP ready");
            string? user = null; bool loggedIn = false, protectData = false; long rest = 0; TcpListener? data = null;
            var pending = new List<byte>();
            var buffer = new byte[1024];
            while (!stop.IsCancellationRequested)
            {
                string? line = null;
                while (line is null)
                {
                    var n = await control.ReadAsync(buffer, stop.Token).ConfigureAwait(false);
                    if (n == 0) return;
                    for (var i = 0; i < n; i++) { if (buffer[i] == '\n') { line = Encoding.UTF8.GetString(pending.ToArray()).TrimEnd('\r'); pending.Clear(); break; } pending.Add(buffer[i]); }
                    if (line is null) continue;
                }
                var sp = line.IndexOf(' '); var verb = (sp < 0 ? line : line[..sp]).ToUpperInvariant(); var arg = sp < 0 ? "" : line[(sp + 1)..];
                lock (gate) Commands.Add(verb == "PASS" ? "PASS ****" : line);
                switch (verb)
                {
                    case "AUTH":
                        if (Tls == FtpTlsMode.Explicit && arg.Equals("TLS", StringComparison.OrdinalIgnoreCase))
                        {
                            await Say("234 Proceed with negotiation.");
                            var ssl = new SslStream(control, false); await ssl.AuthenticateAsServerAsync(certificate!, false, SslProtocols.None, false).ConfigureAwait(false); control = ssl;
                        }
                        else await Say("502 No TLS here.");
                        break;
                    case "USER": user = arg; lock (gate) UsersSeen.Add(arg); await Say(AllowAnonymous && arg == "anonymous" || Users.ContainsKey(arg) ? "331 Password please." : "530 Not allowed."); break;
                    case "PASS":
                        lock (gate) Passwords.Add(arg);
                        if (user == "anonymous" && AllowAnonymous || user is not null && Users.TryGetValue(user, out var good) && good == arg) { loggedIn = true; lock (gate) Logins++; await Say("230 Logged in."); }
                        else await Say("530 Login incorrect.");
                        break;
                    case "PBSZ": await Say("200 PBSZ=0"); break;
                    case "PROT": protectData = arg.Equals("P", StringComparison.OrdinalIgnoreCase); await Say("200 PROT " + arg); break;
                    case "FEAT":
                        if (!AdvertiseFeat) { await Say("500 Unknown command."); break; }
                        var f = new StringBuilder("211-Features:\r\n"); if (SupportSize) f.Append(" SIZE\r\n"); if (SupportMdtm) f.Append(" MDTM\r\n"); if (SupportRest) f.Append(" REST STREAM\r\n"); if (SupportEpsv) f.Append(" EPSV\r\n"); f.Append(" UTF8\r\n211 End");
                        await Say(f.ToString()); break;
                    case "OPTS": await Say("200 OK"); break;
                    case "TYPE": await Say("200 Binary"); break;
                    case "SIZE": if (!loggedIn) { await Say("530 Login first."); break; } if (!SupportSize) await Say("502 SIZE not implemented."); else if (Files.TryGetValue(arg.TrimStart('/'), out var sz)) await Say("213 " + sz.Length); else await Say("550 No such file."); break;
                    case "MDTM": if (!SupportMdtm) await Say("502 MDTM not implemented."); else if (Files.ContainsKey(arg.TrimStart('/'))) await Say("213 " + Modified.UtcDateTime.ToString("yyyyMMddHHmmss")); else await Say("550 No such file."); break;
                    case "REST": if (!SupportRest) await Say("502 REST not implemented."); else if (long.TryParse(arg, out var r) && r >= 0) { rest = r; await Say("350 Restarting at " + r); } else await Say("501 Bad offset."); break;
                    case "EPSV":
                    case "PASV":
                        if (!loggedIn) { await Say("530 Login first."); break; }
                        if (verb == "EPSV" && !SupportEpsv) { await Say("500 EPSV not implemented."); break; }
                        data?.Stop(); data = new TcpListener(IPAddress.Loopback, 0); data.Start();
                        var port = ((IPEndPoint)data.LocalEndpoint).Port;
                        if (verb == "EPSV") await Say($"229 Entering Extended Passive Mode (|||{port}|)");
                        else await Say($"227 Entering Passive Mode ({(PasvAddress ?? "127.0.0.1").Replace('.', ',')},{port / 256},{port % 256})");
                        break;
                    case "RETR":
                        if (!loggedIn || data is null) { await Say("425 Use PASV first."); break; }
                        var path = arg.TrimStart('/');
                        lock (gate) Retrievals.Add((path, rest));
                        if (!Files.TryGetValue(path, out var content)) { await Say("550 No such file."); data.Stop(); data = null; break; }
                        var offset = rest; rest = 0;
                        await Say("150 Opening data connection.");
                        var index = Interlocked.Increment(ref transfers) - 1;
                        using (var dataClient = await data.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false))
                        {
                            data.Stop(); data = null;
                            Stream ds = dataClient.GetStream();
                            try
                            {
                                if (protectData) { var ssl = new SslStream(ds, false); await ssl.AuthenticateAsServerAsync(certificate!, false, SslProtocols.None, false).ConfigureAwait(false); ds = ssl; }
                                var stallAt = StallAfter?.Invoke(index); long sent = 0;
                                for (var at = offset; at < content.Length;)
                                {
                                    var n = (int)Math.Min(16384, content.Length - at);
                                    if (stallAt is { } s && sent >= s) { await Task.Delay(StallFor, stop.Token).ConfigureAwait(false); return; }
                                    await ds.WriteAsync(content.AsMemory((int)at, n), stop.Token).ConfigureAwait(false);
                                    at += n; sent += n;
                                    if (BlockDelay > TimeSpan.Zero) await Task.Delay(BlockDelay, stop.Token).ConfigureAwait(false);
                                }
                                await ds.FlushAsync(stop.Token).ConfigureAwait(false);
                            }
                            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or AuthenticationException) { await Say("426 Connection closed; transfer aborted."); break; }
                        }
                        await Say("226 Transfer complete.");
                        break;
                    case "QUIT": await Say("221 Goodbye."); return;
                    default: await Say("502 Command not implemented."); break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException or AuthenticationException) { }
        finally { lock (gate) open--; }
    }

    public void Dispose() { stop.Cancel(); try { listener.Stop(); } catch (SocketException) { } certificate?.Dispose(); }
}
