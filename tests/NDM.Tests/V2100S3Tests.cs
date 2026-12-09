// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Net.Security;
using System.Security.Cryptography;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S3: pasted checksums (item 32) and FTP / FTPS downloads (item 34), against the loopback <see cref="FaultServer"/> and <see cref="FtpServer"/>.</summary>
internal static class V2100S3Tests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Wait(Func<bool> condition, string message, int seconds = 40)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException(message); await Task.Delay(20); }
    }
    private static DownloadManager Mgr((string Download, string State) p, int segments = 1, double timeoutSeconds = 5, bool trustTestCertificate = false, params int[] backoffMs)
        => new(p.Download, p.State, new DownloadOptions
        {
            MaxSegments = segments, MinimumSegmentSize = 65536, RetryCount = 0, RequestTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            StallBackoff = (backoffMs.Length > 0 ? backoffMs : new[] { 50, 50, 50 }).Select(ms => TimeSpan.FromMilliseconds(ms)).ToArray(),
            LadderPause = TimeSpan.FromMilliseconds(50),
            FtpCertificateCheck = trustTestCertificate ? (RemoteCertificateValidationCallback)((_, _, _, _) => true) : null,
        });
    private static DownloadJob Job(DownloadManager m, string id) => m.Jobs.Single(j => j.Id == id);
    private static bool Ended(DownloadManager m, string id) => Job(m, id).Status is "Failed" or "Completed";
    private static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static string FileSha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static async Task Done(DownloadManager m, string id, string what = "end") => await Wait(() => Ended(m, id), what);

    // ---------------------------------------------------------------- item 32: reading what the user pasted

    public static void ChecksumTextForms()
    {
        var sha256 = Sha256(new byte[] { 1, 2, 3 });
        var md5 = Convert.ToHexString(MD5.HashData(new byte[] { 1 })).ToLowerInvariant();
        var sha1 = Convert.ToHexString(SHA1.HashData(new byte[] { 1 })).ToLowerInvariant();
        var sha384 = Convert.ToHexString(SHA384.HashData(new byte[] { 1 })).ToLowerInvariant();
        var sha512 = Convert.ToHexString(SHA512.HashData(new byte[] { 1 })).ToLowerInvariant();
        void Is(string? text, string algorithm, string hex)
        {
            var c = UserChecksum.Parse(text);
            Check(c is not null && c.Algorithm == algorithm && c.Hex == hex, $"'{text}' should read as {algorithm}: " + c);
        }
        void Not(string? text) => Check(UserChecksum.Parse(text) is null, $"'{text}' is not a checksum");
        Is("sha256:" + sha256, "sha-256", sha256);
        Is("SHA-256 " + sha256, "sha-256", sha256);
        Is("SHA256=" + sha256, "sha-256", sha256);
        Is("sha_256: " + sha256, "sha-256", sha256);
        Is("  " + sha256 + "  ", "sha-256", sha256);
        Is(md5, "md5", md5); Is(sha1, "sha-1", sha1); Is(sha256, "sha-256", sha256); Is(sha384, "sha-384", sha384); Is(sha512, "sha-512", sha512);
        Is("MD5:" + md5.ToUpperInvariant(), "md5", md5);
        Is(sha256.ToUpperInvariant(), "sha-256", sha256);
        Is("sha1 " + sha1, "sha-1", sha1); Is("SHA-384:" + sha384, "sha-384", sha384); Is("sha-512=" + sha512, "sha-512", sha512);
        // lines of a checksum file
        Is(sha256 + "  setup.zip", "sha-256", sha256);
        Is(sha256 + " *setup.zip", "sha-256", sha256);
        Is(sha256 + "\t*my file (1).zip", "sha-256", sha256);
        Is(md5 + "  readme.txt", "md5", md5);
        Is(sha256 + "\r\n", "sha-256", sha256); // the line break copied with a line of a checksum file
        // not checksums
        Not(null); Not(""); Not("   "); Not("hello"); Not("sha256:"); Not("sha256:" + sha256[..63]); Not(sha256 + "0"); Not(sha256[..63] + "g");
        Not("sha1:" + sha256); Not("md5 " + sha1); Not("crc32:abcd1234"); Not(sha256 + "\n" + sha256); Not(sha256[..30]);
        Not("sha256 " + sha256 + " extra"); Not(new string('a', 5000)); Not("sha256:" + sha256 + "\0");
        Check(UserChecksum.FromSaved(UserChecksum.Parse(sha256)!.ToString()) is { } back && back.Hex == sha256, "The saved form reads back");
        Check(UserChecksum.FromSaved("sha-256:zz") is null && UserChecksum.FromSaved("") is null && UserChecksum.FromSaved("nonsense") is null, "A damaged saved value is dropped");
    }

    // ---------------------------------------------------------------- item 32: the check itself

    public static async Task ChecksumOkWithLiveProgress((string Download, string State) p)
    {
        using var server = new FaultServer(24 * 1024 * 1024);
        using var m = Mgr(p, 4);
        var seen = new List<long>();
        var pace = 0;
        m.ChecksumPace = async (_, token) => { if (Interlocked.Increment(ref pace) % 4 == 0) await Task.Delay(20, token); }; // a large file read slowly enough to watch
        var job = await m.AddAsync(new(server.FileUrl, "big.bin", Checksum: UserChecksum.Parse("SHA-256 " + Sha256(server.Payload).ToUpperInvariant())!.ToString()));
        await Done(m, job.Id, "download");
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok, "checksum ok", 60);
        // progress: run it again and sample while it reads
        m.RecheckChecksum(job.Id);
        var clock = Stopwatch.StartNew();
        while (Job(m, job.Id).ChecksumState == ChecksumStates.Checking && clock.Elapsed < TimeSpan.FromSeconds(40)) { seen.Add(Job(m, job.Id).ChecksumCheckedBytes); await Task.Delay(15); }
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && j.ChecksumState == ChecksumStates.Ok, "Checksum OK after the second read: " + j.ChecksumState);
        Check(seen.Count >= 5 && seen.Distinct().Count() >= 4 && seen.Zip(seen.Skip(1)).All(x => x.Second >= x.First), "The progress line moves while the file is read: " + string.Join(",", seen.Take(12)));
        Check(seen.Any(x => x > 0 && x < j.ChecksumTotalBytes) && j.ChecksumTotalBytes == server.Payload.Length, "Progress is partial before the end: total " + j.ChecksumTotalBytes);
        Check(j.PastedChecksum == "sha-256:" + Sha256(server.Payload), "The job carries the checksum in its saved form: " + j.PastedChecksum);
    }

    public static async Task ChecksumNoEffectOnDownload((string Download, string State) p)
    {
        using var server = new FaultServer(6 * 1024 * 1024);
        using var m = Mgr(p, 4);
        var job = await m.AddAsync(new(server.FileUrl, "plain.bin", Checksum: "sha-256:" + Sha256(server.Payload)));
        await Done(m, job.Id);
        var withIt = Job(m, job.Id);
        Check(withIt.Status == "Completed" && withIt.Segments.Count >= 1 && withIt.Segments.All(s => !s.IsActive), "The download finished normally: " + withIt.Status);
        var other = await m.AddAsync(new(server.FileUrl, "plain2.bin"));
        await Done(m, other.Id);
        Check(Job(m, other.Id).Segments.Count >= 2 && withIt.Segments.Count >= 2 && withIt.ConnectionLimit == Job(m, other.Id).ConnectionLimit, "Parallel parts with and without a checksum: " + withIt.Segments.Count + " vs " + Job(m, other.Id).Segments.Count);
        Check(Job(m, other.Id).ChecksumState == "" && Job(m, other.Id).PastedChecksum is null, "A download without a pasted checksum shows nothing");
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok, "ok");
    }

    public static async Task ChecksumMismatchKeepsFile((string Download, string State) p)
    {
        using var server = new FaultServer(2 * 1024 * 1024);
        var wrong = Sha256(new byte[] { 9 });
        using (var m = Mgr(p, 2))
        {
            var job = await m.AddAsync(new(server.FileUrl, "wrong.bin", Checksum: "sha-256:" + wrong));
            await Done(m, job.Id);
            await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Mismatch, "mismatch");
            var j = Job(m, job.Id);
            var path = Path.Combine(p.Download, "wrong.bin");
            Check(j.Status == "Completed" && File.Exists(path) && FileSha256(path) == Sha256(server.Payload), "The file is kept as downloaded: " + j.Status);
            Check(j.ChecksumActual == Sha256(server.Payload), "The checksum the file really has is known: " + j.ChecksumActual);
            m.ResolveChecksum(job.Id, ChecksumChoice.Keep);
            Check(Job(m, job.Id).ChecksumState == ChecksumStates.Kept && File.Exists(path), "Keep leaves the file and the note");
        }
        using (var again = Mgr(p, 2))
        {
            var j = again.Jobs.Single();
            Check(j.ChecksumState == ChecksumStates.Kept && j.PastedChecksum == "sha-256:" + wrong && File.Exists(Path.Combine(p.Download, "wrong.bin")), "The decision survives a restart: " + j.ChecksumState);
            again.ResolveChecksum(j.Id, ChecksumChoice.Ignore);
            var i = again.Jobs.Single();
            Check(i.ChecksumState == "" && i.PastedChecksum is null && File.Exists(Path.Combine(p.Download, "wrong.bin")), "Ignore forgets the checksum and keeps the file");
        }
    }

    public static async Task ChecksumDownloadAgain((string Download, string State) p)
    {
        using var server = new FaultServer(1024 * 1024);
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(server.FileUrl, "again.bin", Checksum: "sha-256:" + Sha256(new byte[] { 1 })));
        await Done(m, job.Id);
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Mismatch, "mismatch");
        m.Redownload(job.Id);
        await Wait(() => Job(m, job.Id).Status == "Completed" && Job(m, job.Id).ChecksumState == ChecksumStates.Mismatch, "second run", 40);
        Check(File.Exists(Path.Combine(p.Download, "again.bin")) && File.Exists(Path.Combine(p.Download, "again (1).bin")), "Download again makes a new copy and never deletes the first: " + string.Join(",", Directory.GetFiles(p.Download).Select(Path.GetFileName)));
    }

    public static async Task ChecksumFromProperties((string Download, string State) p)
    {
        using var server = new FaultServer(1024 * 1024);
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(server.FileUrl, "props.bin"));
        await Done(m, job.Id);
        Check(Job(m, job.Id).ChecksumState == "", "No checksum, no check");
        var bad = Assert<ArgumentException>(() => m.SetChecksum(job.Id, "not a checksum"));
        Check(bad.Message.StartsWith("This is not a checksum"), "The refusal text: " + bad.Message);
        Check(Job(m, job.Id).PastedChecksum is null, "A refused text changes nothing");
        m.SetChecksum(job.Id, Sha256(server.Payload) + "  props.bin");
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok, "ok after pasting into a finished download");
        m.SetChecksum(job.Id, "md5:" + Convert.ToHexString(MD5.HashData(server.Payload)).ToLowerInvariant());
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok && Job(m, job.Id).PastedChecksum!.StartsWith("md5:"), "md5 ok");
        m.SetChecksum(job.Id, null);
        Check(Job(m, job.Id).PastedChecksum is null && Job(m, job.Id).ChecksumState == "", "An empty field clears it");
        var sha1 = Convert.ToHexString(SHA1.HashData(server.Payload)).ToLowerInvariant(); var sha384 = Convert.ToHexString(SHA384.HashData(server.Payload)).ToLowerInvariant(); var sha512 = Convert.ToHexString(SHA512.HashData(server.Payload)).ToLowerInvariant();
        foreach (var form in new[] { sha1, sha384, sha512 })
        {
            m.SetChecksum(job.Id, form); await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok, "ok " + form.Length);
        }
        var add = await Rejected(() => m.AddAsync(new(server.FileUrl, "x.bin", Checksum: "garbage")));
        Check(add, "A request with a damaged checksum is refused when it is added");
    }

    public static async Task ChecksumSurvivesRestartAndRemove((string Download, string State) p)
    {
        using var server = new FaultServer(8 * 1024 * 1024);
        string id;
        using (var m = Mgr(p, 2))
        {
            m.ChecksumPace = async (_, token) => await Task.Delay(40, token); // slow enough to stop in the middle
            var job = await m.AddAsync(new(server.FileUrl, "restart.bin", Checksum: "sha-256:" + Sha256(server.Payload)));
            id = job.Id;
            await Done(m, id);
            await Wait(() => Job(m, id).ChecksumState == ChecksumStates.Checking && Job(m, id).ChecksumCheckedBytes > 0, "the check started");
        }
        using (var again = Mgr(p, 2))
        {
            await Wait(() => again.Jobs.Single().ChecksumState == ChecksumStates.Ok, "the check ran again after the restart", 40);
            Check(File.Exists(Path.Combine(p.Download, "restart.bin")), "The file is still there");
            again.ChecksumPace = async (_, token) => await Task.Delay(40, token);
            again.RecheckChecksum(id);
            await Wait(() => again.Jobs.Single().ChecksumState == ChecksumStates.Checking, "second check");
            again.Remove(id, false);
            Check(!again.Jobs.Any() && File.Exists(Path.Combine(p.Download, "restart.bin")), "Removing the entry stops the check and never touches the file");
        }
    }

    private static T Assert<T>(Action action) where T : Exception
    {
        try { action(); } catch (T ex) { return ex; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static async Task<bool> Rejected(Func<Task> action) { try { await action(); return false; } catch (ArgumentException) { return true; } }

    // ---------------------------------------------------------------- item 34: addresses

    public static void FtpAddressRules()
    {
        FtpTarget Ok(string url) => FtpAddress.TryParse(url, out var e) ?? throw new Exception($"'{url}' should be accepted: {e}");
        void Bad(string url, string why) { if (FtpAddress.TryParse(url, out _) is not null) throw new Exception($"'{url.Replace("\r", "\\r").Replace("\n", "\\n")}' must be refused ({why})"); }
        var a = Ok("ftp://example.org/pub/file.iso");
        Check(a is { Secure: false, ImplicitTls: false, Port: 21, Host: "example.org", Path: "pub/file.iso" } && a.Anonymous && a.LoginUser == "anonymous" && a.FileName == "file.iso", "plain anonymous: " + a);
        var b = Ok("ftp://bob:s3cr%40t%3A%2F@host.test:2121/a%20b/c%C3%A9.txt");
        Check(b.User == "bob" && b.Password == "s3cr@t:/" && b.Path == "a b/cé.txt" && b.Port == 2121 && !b.DisplayUrl.Contains("s3cr") && b.DisplayUrl == "ftp://bob@host.test:2121/a%20b/c%C3%A9.txt", "login and percent-decoding: " + b.DisplayUrl);
        var c = Ok("ftps://host.test/file.bin"); Check(c.Secure && !c.ImplicitTls && c.Port == 21, "ftps on 21 is explicit TLS");
        var d = Ok("ftps://host.test:990/file.bin"); Check(d.Secure && d.ImplicitTls && d.Port == 990, "ftps on 990 is implicit TLS");
        var e = Ok("FTP://[::1]:2121/x.bin"); Check(e.Host == "::1" && e.Port == 2121, "IPv6: " + e.Host);
        Check(Ok("ftp://h/%2Froot/x").Path == "/root/x", "%2F in the first segment stays a slash");
        Check(Ok("ftp://h.test//abs/file.txt").Path == "/abs/file.txt", "a double slash names an absolute path");
        Check(FtpAddress.WithoutPassword("ftp://u:pw@h.test/f.bin") == "ftp://u@h.test/f.bin", "password stripped for display");
        Bad("ftp://", "no server"); Bad("ftp:///file", "no server"); Bad("ftp://host", "no file"); Bad("ftp://host/", "no file"); Bad("ftp://host/dir/", "no file");
        Bad("http://host/file", "other scheme"); Bad("ftpx://host/file", "other scheme"); Bad("ftp://host:0/f", "port"); Bad("ftp://host:99999/f", "port"); Bad("ftp://host:abc/f", "port");
        Bad("ftp://host/a\r\nDELE x", "CRLF in path"); Bad("ftp://host/a\nb", "LF in path"); Bad("ftp://us\ner@host/f", "LF in user"); Bad("ftp://user:pa\rss@host/f", "CR in password");
        Bad("ftp://host/a%0d%0aDELE%20x", "escaped CRLF in path"); Bad("ftp://user%0d%0aQUIT@host/f", "escaped CRLF in user"); Bad("ftp://u:p%0aQUIT@host/f", "escaped LF in password");
        Bad("ftp://host/a%00b", "NUL"); Bad("ftp://host/a\u0085b", "NEL control"); Bad("ftp://host/%ff%fe", "invalid UTF-8"); Bad("ftp://host/%zz", "broken escape"); Bad("ftp://host/%4", "short escape");
        Bad("ftp://host/../etc/passwd", "dot dot"); Bad("ftp://host/a/%2e%2e/b", "escaped dot dot"); Bad("ftp://host/a/./b", "dot segment");
        Bad("ftp://host/" + new string('a', 1100), "long path"); Bad("ftp://" + new string('u', 300) + "@host/f", "long user"); Bad("ftp://host/f " + new string('x', 2100), "long address");
        Bad("", "empty"); Bad("ftp://ho st/f", "space in host"); Bad("ftp://host\\x/f", "backslash host");
    }

    // ---------------------------------------------------------------- item 34: downloads

    public static async Task FtpAnonymousDownload((string Download, string State) p)
    {
        using var ftp = new FtpServer(); var data = FtpServer.MakeFile(2_500_000); ftp.Files["pub/disc.iso"] = data;
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(ftp.Url("pub/disc.iso")));
        Check(job.FileName == "disc.iso", "Name from the address: " + job.FileName);
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "disc.iso")) == Sha256(data), "Exact file: " + j.Status + " " + j.Error);
        Check(j.TotalBytes == data.Length && j.ResumeSupported == true, "Size known and resume offered: " + j.TotalBytes + " " + j.ResumeSupported);
        Check(ftp.UsersSeen.All(u => u == "anonymous") && ftp.Passwords.All(x => x.Contains('@')), "Anonymous login by default: " + string.Join(",", ftp.UsersSeen));
        Check(j.ServerDate == ftp.Modified && j.ServerHost == "127.0.0.1", "The server's date and host are on the job: " + j.ServerDate);
        Check(ftp.CommandsSnapshot().Any(c => c.StartsWith("SIZE ")) && ftp.CommandsSnapshot().Any(c => c.StartsWith("MDTM ")), "Size and date were asked");
    }

    public static async Task FtpSeveralConnections((string Download, string State) p)
    {
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(3) }; var data = FtpServer.MakeFile(6 * 1024 * 1024); ftp.Files["big.bin"] = data;
        using var m = Mgr(p, 4);
        var job = await m.AddAsync(new(ftp.Url("big.bin")));
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "big.bin")) == Sha256(data), "Exact file: " + j.Status + " " + j.Error);
        Check(ftp.MaxOpenConnections >= 3, "Several connections were used at once: " + ftp.MaxOpenConnections);
        Check(ftp.Retrievals.Count(r => r.Offset > 0) >= 2, "The parts started at their offsets with REST: " + string.Join(",", ftp.Retrievals.Select(r => r.Offset)));
    }

    public static async Task FtpPauseResumeWithRest((string Download, string State) p)
    {
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(8) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["resume.bin"] = data;
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(ftp.Url("resume.bin")));
        await Wait(() => Job(m, job.Id).DownloadedBytes > 700_000, "progress");
        m.Pause(job.Id);
        await Wait(() => Job(m, job.Id).Status == "Paused", "paused");
        var saved = Job(m, job.Id).DownloadedBytes;
        ftp.BlockDelay = TimeSpan.Zero;
        m.Resume(job.Id);
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "resume.bin")) == Sha256(data), "Exact file after the resume: " + j.Status + " " + j.Error);
        var resumed = ftp.Retrievals.Last();
        Check(resumed.Offset > 0 && resumed.Offset <= saved && saved - resumed.Offset <= DownloadManager.OverlapBytes, $"Resumed with REST just before the saved position (overlap check): offset {resumed.Offset}, saved {saved}");
    }

    public static async Task FtpFlippedByteIsRefetched((string Download, string State) p)
    {
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(8) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["flip.bin"] = data;
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(ftp.Url("flip.bin")));
        await Wait(() => Job(m, job.Id).DownloadedBytes > 900_000, "progress");
        m.Pause(job.Id); await Wait(() => Job(m, job.Id).Status == "Paused", "paused");
        var part = Directory.GetFiles(p.Download, "*", SearchOption.AllDirectories).Where(f => f.Contains(".ndmpart")).OrderByDescending(f => new FileInfo(f).Length).First();
        using (var fs = new FileStream(part, FileMode.Open, FileAccess.ReadWrite)) { fs.Position = fs.Length - 50; var b = fs.ReadByte(); fs.Position = fs.Length - 50; fs.WriteByte((byte)(b ^ 0xFF)); }
        ftp.BlockDelay = TimeSpan.Zero;
        m.Resume(job.Id); await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "flip.bin")) == Sha256(data), "Exact file after the repair: " + j.Status + " " + j.Error);
        Check(j.NoticeCode == "part-mismatch", "The plain note names the part: " + j.NoticeCode);
        Check(ftp.Retrievals.Count(r => r.Offset == 0) >= 2, "The part was fetched again from its start");
    }

    public static async Task FtpServerWithoutRest((string Download, string State) p)
    {
        using var ftp = new FtpServer { SupportRest = false, BlockDelay = TimeSpan.FromMilliseconds(3) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["norest.bin"] = data;
        using var m = Mgr(p, 4);
        var job = await m.AddAsync(new(ftp.Url("norest.bin")));
        await Wait(() => Job(m, job.Id).DownloadedBytes > 400_000, "progress");
        Check(Job(m, job.Id).ResumeSupported == false && Job(m, job.Id).ActiveConnectionCount <= 1, "Single connection, no resume offered: " + Job(m, job.Id).ResumeSupported + " " + Job(m, job.Id).ActiveConnectionCount);
        m.Pause(job.Id); await Wait(() => Job(m, job.Id).Status == "Paused", "paused");
        ftp.BlockDelay = TimeSpan.Zero;
        m.Resume(job.Id); await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "norest.bin")) == Sha256(data), "Exact file: " + j.Status + " " + j.Error);
        Check(ftp.Retrievals.All(r => r.Offset == 0) && ftp.CommandsSnapshot().All(c => !c.StartsWith("REST ") || c == "REST 0"), "Never asked to restart at an offset: " + string.Join(",", ftp.Retrievals.Select(r => r.Offset)));
        Check(ftp.MaxOpenConnections <= 2, "No parallel transfers: " + ftp.MaxOpenConnections);
    }

    public static async Task FtpServerWithoutSize((string Download, string State) p)
    {
        using var ftp = new FtpServer { SupportSize = false }; var data = FtpServer.MakeFile(900_000); ftp.Files["nosize.bin"] = data;
        using var m = Mgr(p, 4);
        var job = await m.AddAsync(new(ftp.Url("nosize.bin")));
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "nosize.bin")) == Sha256(data), "Exact file without a SIZE answer: " + j.Status + " " + j.Error);
        Check(j.TotalBytes == data.Length, "The total follows the bytes that arrived: " + j.TotalBytes);
    }

    public static async Task FtpStallRecoversAndFails((string Download, string State) p)
    {
        using (var ftp = new FtpServer { StallFor = TimeSpan.FromSeconds(30) })
        {
            var data = FtpServer.MakeFile(1_500_000); ftp.Files["stall.bin"] = data;
            ftp.StallAfter = i => i == 0 ? 400_000 : null; // the first transfer goes silent, the next ones are fine
            using var m = Mgr(p, 1, 1);
            var job = await m.AddAsync(new(ftp.Url("stall.bin")));
            await Done(m, job.Id);
            var j = Job(m, job.Id);
            Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "stall.bin")) == Sha256(data), "Waited out the silence and finished: " + j.Status + " " + j.Error);
            Check(j.Attempts is { } a && a.Contains("No data for 1 s"), "The attempts line says what happened: " + j.Attempts);
        }
        var p2 = (Path.Combine(p.Download, "b"), Path.Combine(p.State, "b"));
        using (var ftp = new FtpServer { StallFor = TimeSpan.FromSeconds(30) })
        {
            ftp.Files["never.bin"] = FtpServer.MakeFile(1_500_000);
            ftp.StallAfter = i => i == 0 ? 300_000 : 1000; // after the first silence every answer stalls before the overlap check is done: no progress
            using var m = Mgr(p2, 1, 1, false, 30, 30);
            var job = await m.AddAsync(new(ftp.Url("never.bin")));
            await Done(m, job.Id);
            var j = Job(m, job.Id);
            Check(j.Status == "Failed" && j.ErrorCode == DownloadManager.StalledCode && j.Error == "The server stopped sending data for 1 second." && !j.Error.Contains("cancel", StringComparison.OrdinalIgnoreCase), "Plain failure: " + j.Status + " " + j.ErrorCode + " " + j.Error);
            Check(j.DownloadedBytes >= 300_000, "The parts are kept: " + j.DownloadedBytes);
        }
    }

    public static async Task FtpLoginFromLinkAndNeverLogged((string Download, string State) p)
    {
        const string password = "p@ss:w/rd #1";
        using var ftp = new FtpServer { AllowAnonymous = false }; ftp.Users["bob"] = password; var data = FtpServer.MakeFile(800_000); ftp.Files["private/secret.bin"] = data;
        string id;
        using (var m = Mgr(p, 1))
        {
            var url = $"ftp://bob:{Uri.EscapeDataString(password)}@127.0.0.1:{ftp.Port}/private/secret.bin";
            var job = await m.AddPausedAsync(new(url)); id = job.Id;
            Check(!job.Url.Contains("p%40ss") && !job.Url.Contains("p@ss") && job.Url == $"ftp://bob@127.0.0.1:{ftp.Port}/private/secret.bin", "The address of the job holds no password: " + job.Url);
            var queue = File.ReadAllText(Path.Combine(p.State, "queue.json"));
            Check(!queue.Contains("p%40ss") && !queue.Contains("p@ss") && !queue.Contains("w/rd") && !queue.Contains(Uri.EscapeDataString(password)), "The queue file holds no readable password");
        }
        using (var m = Mgr(p, 1))
        {
            m.Resume(id); await Done(m, id);
            var j = Job(m, id);
            Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "secret.bin")) == Sha256(data), "The password came back from the protected store after a restart: " + j.Status + " " + j.Error);
            Check(ftp.Passwords.Count > 0 && ftp.Passwords.All(x => x == password) && ftp.UsersSeen.All(u => u == "bob"), "The server received the decoded login: " + string.Join("|", ftp.Passwords));
            Check(!(j.Error ?? "").Contains("p@ss") && !(j.Attempts ?? "").Contains("p@ss"), "No password in the error or attempts");
            var diag = string.Join("\n", m.Jobs.Select(x => x.Url + x.Error + x.Attempts));
            Check(!diag.Contains("p@ss") && !diag.Contains("w/rd"), "No password anywhere on the job");
        }
        Check(!File.ReadAllText(Path.Combine(p.State, "queue.json")).Contains("p%40ss"), "Completed: still no readable password on disk");
    }

    public static async Task FtpWrongLoginFailsPlainly((string Download, string State) p)
    {
        using var ftp = new FtpServer { AllowAnonymous = false }; ftp.Users["bob"] = "right"; ftp.Files["f.bin"] = FtpServer.MakeFile(10_000);
        using var m = new DownloadManager(p.Download, p.State, new DownloadOptions { RetryCount = 3, RequestTimeout = TimeSpan.FromSeconds(5) });
        var job = await m.AddAsync(new($"ftp://bob:wrong-pass-123@127.0.0.1:{ftp.Port}/f.bin"));
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Failed" && j.ErrorCode == "ftp-login" && j.Error!.StartsWith("The server refused the login (530)") && !j.Error.Contains("wrong-pass"), "Plain login failure without the password: " + j.Error);
        Check(ftp.Logins == 0 && ftp.CommandsSnapshot().Count(c => c.StartsWith("USER ")) == 1, "A refused login is not retried: " + ftp.CommandsSnapshot().Count(c => c.StartsWith("USER ")));
    }

    public static async Task FtpInjectionIsRefused((string Download, string State) p)
    {
        using var ftp = new FtpServer(); ftp.Files["a.bin"] = FtpServer.MakeFile(1000); ftp.Files["x"] = FtpServer.MakeFile(10);
        using var m = Mgr(p, 1);
        foreach (var url in new[] { $"ftp://127.0.0.1:{ftp.Port}/a.bin%0d%0aDELE%20x", $"ftp://127.0.0.1:{ftp.Port}/a.bin\r\nDELE x", $"ftp://anonymous%0d%0aQUIT:x@127.0.0.1:{ftp.Port}/a.bin", $"ftp://u:p%0d%0aDELE%20x@127.0.0.1:{ftp.Port}/a.bin", $"ftp://127.0.0.1:{ftp.Port}/../a.bin" })
            Check(await Rejected(() => m.AddAsync(new(url))), "Refused: " + url.Replace("\r", "\\r").Replace("\n", "\\n"));
        var many = await m.AddManyAsync(new DownloadRequest[] { new($"ftp://127.0.0.1:{ftp.Port}/a.bin%0aDELE%20x"), new(ftp.Url("a.bin")) });
        Check(many.Failed.Count == 1 && many.Added.Count == 1, "In a batch only the bad one is refused");
        await Task.Delay(300);
        Check(ftp.CommandsSnapshot().All(c => !c.StartsWith("DELE") && !c.StartsWith("QUIT") || c == "QUIT"), "No injected command reached the server: " + string.Join("|", ftp.CommandsSnapshot().Where(c => c.StartsWith("DELE"))));
    }

    public static async Task FtpNotFoundAndBusy((string Download, string State) p)
    {
        using var ftp = new FtpServer(); ftp.Files["there.bin"] = FtpServer.MakeFile(500_000);
        using var m = new DownloadManager(p.Download, p.State, new DownloadOptions { RetryCount = 3, RequestTimeout = TimeSpan.FromSeconds(5) });
        var job = await m.AddAsync(new(ftp.Url("missing.bin")));
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Failed" && j.ErrorCode == "ftp-notfound" && j.Error == "The file was not found on the server." && ftp.CommandsSnapshot().Count(c => c.StartsWith("SIZE ")) == 1, "Not found is plain and not retried: " + j.Error);
        var check = await m.CheckLinkAsync(new(ftp.Url("missing.bin")));
        Check(check.Availability == LinkAvailability.Offline, "The link check says offline for a missing file");
        var ok = await m.CheckLinkAsync(new(ftp.Url("there.bin")));
        Check(ok.Availability == LinkAvailability.Online && ok.Length == 500_000 && ok.FileName == "there.bin" && ok.Modified == ftp.Modified && !ok.IsPage, "The link check reports size and date: " + ok);
        var down = await m.CheckLinkAsync(new("ftp://127.0.0.1:1/x.bin"));
        Check(down.Availability == LinkAvailability.Unknown, "A server that does not answer is unknown, not offline");
    }

    public static async Task FtpConnectionLimitStepsDown((string Download, string State) p)
    {
        using var ftp = new FtpServer { MaxConnections = 1, BlockDelay = TimeSpan.FromMilliseconds(2) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["limit.bin"] = data;
        using var m = Mgr(p, 4);
        var job = await m.AddAsync(new(ftp.Url("limit.bin")));
        await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "limit.bin")) == Sha256(data), "Finished although the server allows one connection: " + j.Status + " " + j.Error);
        Check(j.ConnectionLimit == 1 && j.Attempts is { } a && a.Contains("connections"), "The connection count stepped down and says so: " + j.ConnectionLimit + " " + j.Attempts);
    }

    public static async Task FtpChangedFileAsksBeforeRestart((string Download, string State) p)
    {
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(8) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["moved.bin"] = data;
        using var m = Mgr(p, 1);
        var job = await m.AddAsync(new(ftp.Url("moved.bin")));
        await Wait(() => Job(m, job.Id).DownloadedBytes > 600_000, "progress");
        m.Pause(job.Id); await Wait(() => Job(m, job.Id).Status == "Paused", "paused");
        ftp.Modified = ftp.Modified.AddDays(3); ftp.BlockDelay = TimeSpan.Zero;
        m.Resume(job.Id); await Done(m, job.Id);
        var j = Job(m, job.Id);
        Check(j.Status == "Failed" && j.ErrorCode == DownloadManager.FileChangedCode && j.DownloadedBytes > 0, "A changed date stops the job and keeps the parts: " + j.Status + " " + j.ErrorCode);
        m.StartOver(job.Id); await Done(m, job.Id);
        Check(Job(m, job.Id).Status == "Completed" && FileSha256(Path.Combine(p.Download, "moved.bin")) == Sha256(data), "After the user agrees it starts over: " + Job(m, job.Id).Status);
    }

    public static async Task FtpIgnoresPassiveAddress((string Download, string State) p)
    {
        using var ftp = new FtpServer { SupportEpsv = false, PasvAddress = "10.255.255.1" }; var data = FtpServer.MakeFile(700_000); ftp.Files["pasv.bin"] = data;
        using var m = Mgr(p, 1, 3);
        var job = await m.AddAsync(new(ftp.Url("pasv.bin")));
        await Done(m, job.Id);
        Check(Job(m, job.Id).Status == "Completed" && FileSha256(Path.Combine(p.Download, "pasv.bin")) == Sha256(data), "PASV without EPSV works and the address the server names is ignored: " + Job(m, job.Id).Error);
        Check(ftp.CommandsSnapshot().Any(c => c == "PASV") && ftp.CommandsSnapshot().Any(c => c == "EPSV"), "EPSV was tried first, then PASV");
    }

    public static async Task FtpExplicitTls((string Download, string State) p)
    {
        using var ftp = new FtpServer(FtpTlsMode.Explicit); var data = FtpServer.MakeFile(1_200_000); ftp.Files["secure.bin"] = data;
        using (var m = Mgr(p, 2, 5, trustTestCertificate: true))
        {
            var job = await m.AddAsync(new(ftp.Url("secure.bin", secure: true)));
            await Done(m, job.Id);
            var j = Job(m, job.Id);
            Check(j.Status == "Completed" && FileSha256(Path.Combine(p.Download, "secure.bin")) == Sha256(data), "Exact file over explicit TLS: " + j.Status + " " + j.Error);
            var cmds = ftp.CommandsSnapshot().ToList();
            Check(cmds.IndexOf("AUTH TLS") < cmds.ToList().FindIndex(c => c.StartsWith("USER ")) && cmds.Contains("PROT P") && cmds.Contains("PBSZ 0"), "TLS first, then the login, data protected: " + string.Join("|", cmds.Take(6)));
        }
        var p2 = (Path.Combine(p.Download, "n"), Path.Combine(p.State, "n"));
        using var strict = Mgr(p2, 1);
        var refused = await strict.AddAsync(new(ftp.Url("secure.bin", secure: true)));
        await Done(strict, refused.Id);
        var f = Job(strict, refused.Id);
        Check(f.Status == "Failed" && f.ErrorCode == "ftp-tls" && f.Error!.Contains("certificate"), "An untrusted certificate is refused by default with plain words: " + f.Error);
        Check(ftp.Passwords.Count == 2 || ftp.Passwords.Count > 0, "(the trusted run logged in)");
    }

    public static async Task FtpImplicitTls((string Download, string State) p)
    {
        FtpServer ftp;
        try { ftp = new FtpServer(FtpTlsMode.Implicit, FtpAddress.ImplicitPort); }
        catch (System.Net.Sockets.SocketException) { Console.WriteLine("    (port 990 is busy on this PC: the implicit TLS check is skipped)"); return; }
        using (ftp)
        {
            var data = FtpServer.MakeFile(900_000); ftp.Files["implicit.bin"] = data;
            using var m = Mgr(p, 1, 5, trustTestCertificate: true);
            var job = await m.AddAsync(new("ftps://127.0.0.1:990/implicit.bin"));
            await Done(m, job.Id);
            Check(Job(m, job.Id).Status == "Completed" && FileSha256(Path.Combine(p.Download, "implicit.bin")) == Sha256(data), "Exact file over implicit TLS on port 990: " + Job(m, job.Id).Error);
            Check(!ftp.CommandsSnapshot().Contains("AUTH TLS"), "Implicit TLS does not ask for AUTH TLS");
        }
    }

    public static async Task FtpWithPastedChecksum((string Download, string State) p)
    {
        using var ftp = new FtpServer(); var data = FtpServer.MakeFile(1_000_000); ftp.Files["sum.bin"] = data;
        using var m = Mgr(p, 2);
        var job = await m.AddAsync(new(ftp.Url("sum.bin"), Checksum: UserChecksum.Parse(Sha256(data) + "  sum.bin")!.ToString()));
        await Done(m, job.Id);
        await Wait(() => Job(m, job.Id).ChecksumState == ChecksumStates.Ok, "ok");
        Check(Job(m, job.Id).Status == "Completed", "FTP file checked against the pasted checksum");
    }

    public static async Task FtpRestartKeepsJobAndPartsAreSafe((string Download, string State) p)
    {
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(8) }; var data = FtpServer.MakeFile(3 * 1024 * 1024); ftp.Files["restart.bin"] = data;
        string id;
        using (var m = Mgr(p, 2))
        {
            var job = await m.AddAsync(new(ftp.Url("restart.bin"))); id = job.Id;
            await Wait(() => Job(m, id).DownloadedBytes > 500_000, "progress");
        }
        ftp.BlockDelay = TimeSpan.Zero;
        using (var m = Mgr(p, 2))
        {
            var j0 = m.Jobs.Single();
            Check(j0.Url.StartsWith("ftp://127.0.0.1") && j0.Status is "Paused" or "Queued", "Restored as a paused FTP job: " + j0.Status + " " + j0.Url);
            m.Resume(id); await Done(m, id);
            Check(Job(m, id).Status == "Completed" && FileSha256(Path.Combine(p.Download, "restart.bin")) == Sha256(data), "Finished after the restart: " + Job(m, id).Error);
        }
    }
}
