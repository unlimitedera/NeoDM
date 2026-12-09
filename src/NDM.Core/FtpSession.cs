// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
// sextant lends the quiet door for the heron
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;

namespace NDM.Core;

/// <summary>2.1.0: an FTP failure in plain words. <see cref="Code"/> is one of <c>ftp-login</c>, <c>ftp-notfound</c>, <c>ftp-tls</c>, <c>ftp-busy</c>, <c>ftp-resume</c>, <c>ftp-protocol</c>. A <see cref="Fatal"/> failure is not retried;
/// a <see cref="Refusal"/> (too many connections) lets the engine use fewer connections.</summary>
internal sealed class FtpException : IOException
{
    public string Code { get; }
    public bool Fatal { get; }
    public bool Refusal { get; }
    public FtpException(string code, string message, bool fatal, bool refusal = false) : base(message) { Code = code; Fatal = fatal; Refusal = refusal; }
}

internal sealed record FtpReply(int Code, string Text)
{
    public bool Positive => Code is >= 200 and < 300;
    public bool Preliminary => Code is >= 100 and < 200;
    public bool Intermediate => Code is >= 300 and < 400;
}

/// <summary>What the engine may set for FTP: the wait for an answer, and (tests only) how the server certificate is judged. Null callback = the system's own certificate check.</summary>
internal sealed record FtpSettings(TimeSpan Timeout, RemoteCertificateValidationCallback? Certificate);

/// <summary>2.1.0: one FTP control connection (explicit TLS after AUTH TLS, or implicit TLS from the first byte), written for this engine. It never builds a command from text that holds CR, LF or NUL,
/// ignores the address a server gives for passive transfers (the data connection goes to the host the control connection reached) and never puts the password into an error text.</summary>
internal sealed class FtpSession : IAsyncDisposable
{
    private readonly FtpTarget target;
    private readonly FtpSettings settings;
    private readonly string password;
    private TcpClient? tcp;
    private Stream? stream;
    private bool dataProtected, loggedIn;
    private readonly byte[] buffer = new byte[4096];
    private int bufferPos, bufferLen;
    public HashSet<string> Features { get; } = new(StringComparer.OrdinalIgnoreCase);
    public IPAddress? RemoteAddress { get; private set; }
    private readonly int timeoutSeconds;

    private FtpSession(FtpTarget target, string password, FtpSettings settings)
    {
        this.target = target; this.settings = settings; this.password = password;
        timeoutSeconds = (int)Math.Max(1, Math.Round(settings.Timeout.TotalSeconds));
    }

    /// <summary>Connects, secures the connection when asked (ftps), logs in and switches to binary mode.</summary>
    public static async Task<FtpSession> OpenAsync(FtpTarget target, FtpSettings settings, CancellationToken token)
    {
        var session = new FtpSession(target, target.LoginPassword, settings);
        try { await session.StartAsync(token).ConfigureAwait(false); return session; }
        catch { await session.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private async Task StartAsync(CancellationToken token)
    {
        tcp = new TcpClient { NoDelay = true };
        using (var cts = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            cts.CancelAfter(settings.Timeout);
            try { await tcp.ConnectAsync(target.Host, target.Port, cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new DownloadManager.StalledException(timeoutSeconds, true); }
            catch (SocketException ex) { throw new FtpException("ftp-protocol", "Could not connect to " + target.Host + " (" + ex.SocketErrorCode + ").", false); }
        }
        RemoteAddress = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address is { } remote ? (remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote) : null;
        stream = tcp.GetStream();
        if (target.ImplicitTls) await SecureAsync(token).ConfigureAwait(false);
        var hello = await ReadReplyAsync(token).ConfigureAwait(false);
        if (hello.Code == 421) throw Busy(hello);
        if (!hello.Positive) throw Protocol(hello);
        if (target.Secure && !target.ImplicitTls)
        {
            var auth = await CommandAsync("AUTH TLS", token).ConfigureAwait(false);
            if (auth.Code is not 234 and not 334) throw new FtpException("ftp-tls", "This server does not offer a secure (TLS) connection.", true);
            await SecureAsync(token).ConfigureAwait(false);
        }
        var user = await CommandAsync("USER " + target.LoginUser, token).ConfigureAwait(false);
        if (user.Code == 421) throw Busy(user);
        if (user.Intermediate)
        {
            var pass = await CommandAsync("PASS " + password, token, secret: true).ConfigureAwait(false);
            if (pass.Code == 421) throw Busy(pass);
            if (!pass.Positive) throw Login(pass);
        }
        else if (!user.Positive) throw Login(user);
        loggedIn = true;
        if (target.Secure)
        {
            var pbsz = await CommandAsync("PBSZ 0", token).ConfigureAwait(false);
            if (pbsz.Positive)
            {
                var prot = await CommandAsync("PROT P", token).ConfigureAwait(false);
                dataProtected = prot.Positive;
            }
            if (!dataProtected) throw new FtpException("ftp-tls", "This server does not protect its data connections (TLS).", true);
        }
        var feat = await CommandAsync("FEAT", token).ConfigureAwait(false);
        if (feat.Positive) foreach (var line in feat.Text.Split('\n')) { var f = line.Trim(); if (f.Length > 0 && f.Length < 64) Features.Add(f.Split(' ')[0]); }
        if (Features.Contains("UTF8")) { try { await CommandAsync("OPTS UTF8 ON", token).ConfigureAwait(false); } catch (FtpException) { } }
        var type = await CommandAsync("TYPE I", token).ConfigureAwait(false);
        if (!type.Positive) throw Protocol(type);
    }

    private async Task SecureAsync(CancellationToken token)
    {
        var ssl = new SslStream(stream!, false, settings.Certificate);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(settings.Timeout);
        try
        {
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = target.Host, EnabledSslProtocols = SslProtocols.None, RemoteCertificateValidationCallback = settings.Certificate }, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new DownloadManager.StalledException(timeoutSeconds, true); }
        catch (AuthenticationException) { throw new FtpException("ftp-tls", "The server's certificate is not trusted, so the secure connection was refused.", true); }
        catch (IOException ex) when (ex.InnerException is AuthenticationException or System.ComponentModel.Win32Exception) { throw new FtpException("ftp-tls", "The secure (TLS) connection to the server could not be made.", true); }
        stream = ssl;
        bufferPos = bufferLen = 0;
    }

    private FtpException Login(FtpReply reply) => new("ftp-login", "The server refused the login (" + reply.Code + ")." + Detail(reply), true);
    private FtpException Busy(FtpReply reply) => new("ftp-busy", "The server is busy or has too many connections (" + reply.Code + ")." + Detail(reply), false, refusal: true);
    private FtpException Protocol(FtpReply reply) => new("ftp-protocol", "The server answered unexpectedly (" + reply.Code + ")." + Detail(reply), false);

    /// <summary>The server's own words, cut short, without control characters and without the password.</summary>
    private string Detail(FtpReply reply)
    {
        var text = Scrub(reply.Text);
        return text.Length == 0 ? "" : " " + (text.Length > 160 ? text[..160] : text);
    }

    private string Scrub(string text)
    {
        var clean = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (password.Length > 0) clean = clean.Replace(password, "***", StringComparison.Ordinal);
        return clean;
    }

    public async Task<FtpReply> CommandAsync(string command, CancellationToken token, bool secret = false)
    {
        if (command.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) throw new FtpException("ftp-protocol", "A command with a line break was refused.", true);
        var bytes = Encoding.UTF8.GetBytes(command + "\r\n");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(settings.Timeout);
        try { await stream!.WriteAsync(bytes, cts.Token).ConfigureAwait(false); await stream.FlushAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new DownloadManager.StalledException(timeoutSeconds, true); }
        return await ReadReplyAsync(token).ConfigureAwait(false);
    }

    private async Task<FtpReply> ReadReplyAsync(CancellationToken token)
    {
        var first = await ReadLineAsync(token).ConfigureAwait(false);
        if (first.Length < 3 || !char.IsAsciiDigit(first[0]) || !char.IsAsciiDigit(first[1]) || !char.IsAsciiDigit(first[2])) throw new FtpException("ftp-protocol", "The server did not answer like an FTP server.", true);
        var code = int.Parse(first.AsSpan(0, 3));
        var text = new StringBuilder(first.Length > 4 ? first[4..] : "");
        if (first.Length > 3 && first[3] == '-')
        {
            for (var lines = 0; lines < 200; lines++)
            {
                var line = await ReadLineAsync(token).ConfigureAwait(false);
                if (line.Length >= 4 && line.StartsWith(first[..3], StringComparison.Ordinal) && line[3] == ' ') { text.Append('\n').Append(line[4..]); return new FtpReply(code, text.ToString()); }
                text.Append('\n').Append(line.StartsWith(first[..3], StringComparison.Ordinal) && line.Length > 4 && line[3] == '-' ? line[4..] : line);
                if (text.Length > 16384) break;
            }
            throw new FtpException("ftp-protocol", "The server's answer was too long.", true);
        }
        return new FtpReply(code, text.ToString());
    }

    private async Task<string> ReadLineAsync(CancellationToken token)
    {
        var line = new StringBuilder();
        var raw = new List<byte>(128);
        while (true)
        {
            if (bufferPos >= bufferLen)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(settings.Timeout);
                try { bufferLen = await stream!.ReadAsync(buffer, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new DownloadManager.StalledException(timeoutSeconds, true); }
                bufferPos = 0;
                if (bufferLen == 0) throw new FtpException("ftp-protocol", "The server closed the connection.", false);
            }
            var b = buffer[bufferPos++];
            if (b == '\n') break;
            if (b != '\r') raw.Add(b);
            if (raw.Count > 8192) throw new FtpException("ftp-protocol", "The server sent a line that is too long.", true);
        }
        line.Append(Encoding.UTF8.GetString(raw.ToArray()));
        return line.ToString();
    }

    /// <summary>The file's size, or null when the server does not know the SIZE command. A missing file is a fatal <c>ftp-notfound</c>.</summary>
    public async Task<long?> SizeAsync(string path, CancellationToken token)
    {
        var reply = await CommandAsync("SIZE " + path, token).ConfigureAwait(false);
        if (reply.Code == 213 && long.TryParse(reply.Text.Trim().Split(' ')[^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var size) && size >= 0) return size;
        if (reply.Code is 500 or 501 or 502 or 504) return null;
        if (reply.Code == 421) throw Busy(reply);
        if (reply.Code is 550 or 450) throw new FtpException("ftp-notfound", "The file was not found on the server.", true);
        return null;
    }

    /// <summary>The file's date from MDTM (UTC), or null when the server does not tell.</summary>
    public async Task<DateTimeOffset?> ModifiedAsync(string path, CancellationToken token)
    {
        var reply = await CommandAsync("MDTM " + path, token).ConfigureAwait(false);
        if (reply.Code != 213) return null;
        var text = reply.Text.Trim().Split(' ')[^1];
        var dot = text.IndexOf('.'); if (dot > 0) text = text[..dot];
        return DateTimeOffset.TryParseExact(text, "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var when) ? when : null;
    }

    /// <summary>Whether the server restarts transfers at an offset (REST). The FEAT list is trusted when it shows REST; otherwise REST 0 is tried once.</summary>
    public async Task<bool> SupportsRestAsync(CancellationToken token)
    {
        if (Features.Contains("REST")) return true;
        var reply = await CommandAsync("REST 0", token).ConfigureAwait(false);
        return reply.Intermediate;
    }

    /// <summary>Starts RETR of <paramref name="path"/> at <paramref name="offset"/> and returns the data stream. The caller reads and disposes it, then calls <see cref="FinishAsync"/> when it read to the end.</summary>
    public async Task<Stream> RetrieveAsync(string path, long offset, CancellationToken token)
    {
        var (data, dataTcp) = await OpenDataAsync(token).ConfigureAwait(false);
        try
        {
            if (offset > 0)
            {
                var rest = await CommandAsync("REST " + offset.ToString(System.Globalization.CultureInfo.InvariantCulture), token).ConfigureAwait(false);
                if (!rest.Intermediate) throw new FtpException("ftp-resume", "This server cannot continue a download at a position.", true);
            }
            var retr = await CommandAsync("RETR " + path, token).ConfigureAwait(false);
            if (retr.Code == 421) throw Busy(retr);
            if (retr.Code is 550 or 450) throw new FtpException("ftp-notfound", "The file was not found on the server.", true);
            if (retr.Code is 530 or 532) throw Login(retr);
            if (!retr.Preliminary) throw Protocol(retr);
            Stream result = data;
            if (dataProtected)
            {
                var ssl = new SslStream(data, false, settings.Certificate);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(settings.Timeout);
                try { await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = target.Host, EnabledSslProtocols = SslProtocols.None, RemoteCertificateValidationCallback = settings.Certificate }, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new DownloadManager.StalledException(timeoutSeconds, true); }
                catch (Exception ex) when (ex is AuthenticationException or IOException) { throw new FtpException("ftp-tls", "The secure (TLS) data connection to the server could not be made.", true); }
                result = ssl;
            }
            return new OwnedStream(result, dataTcp);
        }
        catch { dataTcp.Dispose(); throw; }
    }

    /// <summary>After the data stream was read to its end: the server's closing answer (226). A failure here after all bytes arrived is not an error of the bytes, so it is only reported.</summary>
    public async Task<FtpReply?> FinishAsync(CancellationToken token)
    {
        try { return await ReadReplyAsync(token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is FtpException or DownloadManager.StalledException) { return null; }
    }

    private async Task<(NetworkStream Data, TcpClient Tcp)> OpenDataAsync(CancellationToken token)
    {
        int port = 0;
        var epsv = await CommandAsync("EPSV", token).ConfigureAwait(false);
        if (epsv.Code == 229)
        {
            var open = epsv.Text.IndexOf("(|||", StringComparison.Ordinal); var close = epsv.Text.IndexOf("|)", StringComparison.Ordinal);
            if (open >= 0 && close > open + 4 && int.TryParse(epsv.Text.AsSpan(open + 4, close - open - 4), out var p) && p is > 0 and <= 65535) port = p;
        }
        if (port == 0)
        {
            if (RemoteAddress is { AddressFamily: not AddressFamily.InterNetwork }) throw Protocol(epsv);
            var pasv = await CommandAsync("PASV", token).ConfigureAwait(false);
            if (pasv.Code == 421) throw Busy(pasv);
            if (pasv.Code != 227) throw Protocol(pasv);
            var open = pasv.Text.IndexOf('('); var close = pasv.Text.IndexOf(')');
            var inner = open >= 0 && close > open ? pasv.Text[(open + 1)..close] : pasv.Text;
            var numbers = inner.Split(',').Select(x => x.Trim()).ToArray();
            if (numbers.Length < 6 || !int.TryParse(numbers[^2], out var hi) || !int.TryParse(numbers[^1], out var lo) || hi is < 0 or > 255 || lo is < 0 or > 255) throw Protocol(pasv);
            port = hi * 256 + lo;
            if (port == 0) throw Protocol(pasv);
        }
        var client = new TcpClient { NoDelay = true, ReceiveBufferSize = 256 * 1024 };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(settings.Timeout);
        try { await client.ConnectAsync(RemoteAddress ?? IPAddress.Loopback, port, cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { client.Dispose(); throw new DownloadManager.StalledException(timeoutSeconds, true); }
        catch (SocketException ex) { client.Dispose(); throw new FtpException("ftp-protocol", "Could not open the data connection (" + ex.SocketErrorCode + ").", false); }
        catch { client.Dispose(); throw; }
        return (client.GetStream(), client);
    }

    /// <summary>Says goodbye (QUIT) and waits a moment for the answer so the server frees its connection slot at once, then closes. Never throws.</summary>
    public async ValueTask DisposeAsync()
    {
        if (stream is not null && loggedIn)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                var bytes = Encoding.ASCII.GetBytes("QUIT\r\n");
                await stream.WriteAsync(bytes, cts.Token).ConfigureAwait(false); await stream.FlushAsync(cts.Token).ConfigureAwait(false);
                for (var i = 0; i < 3; i++) { var reply = await ReadReplyAsync(cts.Token).ConfigureAwait(false); if (reply.Code == 221) break; }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException or OperationCanceledException or FtpException or InvalidOperationException or DownloadManager.StalledException) { }
        }
        try { stream?.Dispose(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException) { }
        try { tcp?.Dispose(); } catch (Exception ex) when (ex is ObjectDisposedException or SocketException) { }
    }

    /// <summary>The data stream together with the socket behind it: disposing one closes the other.</summary>
    private sealed class OwnedStream(Stream inner, TcpClient tcp) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) { try { inner.Dispose(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } tcp.Dispose(); } base.Dispose(disposing); }
    }
}
