// 압축 엔진: zip(병렬 deflate / 스트리밍 zip64 / AES-256)과 tar.zst(병렬 zstd)를 만들고, 풀고, 목록을 읽는다. WPF에 의존하지 않아 테스트 프로젝트가 그대로 가져다 쓴다.
using System.IO.Compression;
using System.Text;
using ICSharpCode.SharpZipLib.Checksum;
using ICSharpCode.SharpZipLib.Tar;
using ICSharpCode.SharpZipLib.Zip;
using ZstdSharp;
using ZipFile = ICSharpCode.SharpZipLib.Zip.ZipFile;

namespace ZipRush;

public sealed record Entry(string Name, bool IsDir, long Size, long Packed, DateTime Modified);

/// <summary>압축 엔진. zip(병렬 deflate / 스트리밍 zip64 / AES 암호)과 tar.zst(병렬 zstd 프레임)를 다룬다.
/// Compress·Extract는 건너뛰거나 이름을 바꾼 항목 등 사용자에게 알릴 내용을 문자열 목록으로 돌려준다.</summary>
public static class Archive
{
    #region 필드·초기화
    sealed record Item(string Path, string Name, bool Dir);

    // 이 크기 이상의 파일이 있으면 zip을 메모리에 쌓지 않고 스트리밍(zip64)으로 만든다
    internal static long BigFileBytes = 64L << 20;

    static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "CON", "PRN", "AUX", "NUL" };
    static readonly EnumerationOptions Flat = new() { IgnoreInaccessible = true, AttributesToSkip = 0 };

    static Archive()
    {
        for (int i = 1; i <= 9; i++) { Reserved.Add("COM" + i); Reserved.Add("LPT" + i); }
    }

    #endregion

    #region 확장자·이름 도우미

    public static bool IsZip(string p) => p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    public static bool IsArchive(string p) => IsZip(p) || p.EndsWith(".zst", StringComparison.OrdinalIgnoreCase);

    public static string StemOf(string path)
    {
        var n = Path.GetFileName(path);
        foreach (var ext in new[] { ".tar.zst", ".zst", ".zip" })
            if (n.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return n[..^ext.Length];
        return n;
    }

    public static string Unique(string basePath, string ext = "")
    {
        var p = basePath + ext;
        for (int n = 1; File.Exists(p) || Directory.Exists(p); n++) p = $"{basePath} ({n}){ext}";
        return p;
    }

    static string Norm(string n) => n.Replace('\\', '/').TrimEnd('/');

    static bool Sel(string name, ICollection<string>? m) =>
        m == null || m.Any(x => name == x || name.StartsWith(x + "/"));

    #endregion

    #region 목록

    public static List<Entry> List(string path)
    {
        var list = new List<Entry>();
        if (IsZip(path))
        {
            using var zf = new ZipFile(path);
            foreach (ZipEntry e in zf)
                list.Add(new Entry(Norm(e.Name), e.IsDirectory, e.Size, e.CompressedSize, e.DateTime));
            return list;
        }
        using var fs = File.OpenRead(path);
        using var tar = new TarInputStream(new DecompressionStream(fs), Encoding.UTF8);
        TarEntry? t;
        while ((t = tar.GetNextEntry()) != null)
            list.Add(new Entry(Norm(t.Name), t.IsDirectory, t.Size, -1, t.ModTime.ToLocalTime()));
        return list;
    }

    public static bool NeedsPassword(string path)
    {
        if (!IsZip(path)) return false;
        using var zf = new ZipFile(path);
        foreach (ZipEntry e in zf) if (e.IsCrypted) return true;
        return false;
    }

    /// <summary>풀면 덮어쓰게 될 기존 파일 수</summary>
    public static int CountExisting(IEnumerable<Entry> entries, string dst, ICollection<string>? members) =>
        entries.Count(e => !e.IsDir && Sel(e.Name, members) && TryTarget(dst, e.Name) is { } t && File.Exists(t));

    static string? TryTarget(string dst, string name)
    {
        try { return Target(dst, name, new List<string>()); } catch { return null; }
    }

    #endregion

    #region 풀기

    /// <param name="dst">null이면 풀지 않고 끝까지 읽기만 한다(검사)</param>
    /// <param name="members">풀 항목 이름(폴더면 하위 전체). null이면 전부</param>
    /// <returns>이름을 바꿔 풀었거나 풀지 못한 항목 등 알릴 내용</returns>
    public static List<string> Extract(string path, string? dst, ICollection<string>? members = null,
                                       string? pwd = null, IProgress<double>? prog = null, CancellationToken ct = default)
    {
        var notes = new List<string>();
        var zone = dst == null ? null : Zone(path);
        if (IsZip(path)) ExtractZip(path, dst, members, pwd, prog, notes, zone, ct);
        else ExtractTar(path, dst, members, prog, notes, zone, ct);
        return notes;
    }

    const int MaxFailures = 20;

    static void Failed(List<string> notes, ref int fails, string name, Exception ex)
    {
        notes.Add($"풀지 못함: {name} ({ex.Message.Split('\n')[0]})");
        if (++fails > MaxFailures) throw new IOException("풀지 못하는 파일이 너무 많아 중단했습니다. 첫 오류: " + notes.First(n => n.StartsWith("풀지 못함")));
    }

    static void ExtractZip(string path, string? dst, ICollection<string>? members, string? pwd, IProgress<double>? prog,
                           List<string> notes, string? zone, CancellationToken ct)
    {
        using var zf = new ZipFile(path) { Password = string.IsNullOrEmpty(pwd) ? null : pwd };
        var sel = zf.Cast<ZipEntry>().Where(e => Sel(Norm(e.Name), members)).ToList();
        double total = Math.Max(1, sel.Sum(e => e.Size)); long done = 0; int fails = 0;
        foreach (var e in sel)
        {
            ct.ThrowIfCancellationRequested();
            var name = Norm(e.Name);
            try
            {
                if (e.IsDirectory) MakeDir(dst, name, notes);
                else
                {
                    using var input = zf.GetInputStream(e);
                    Write(dst, name, e.DateTime, zone, notes, o => Copy(input, o, ct, -1, n => { done += n; prog?.Report(done * 100 / total); }));
                }
            }
            // 이름·권한 문제는 그 항목만 건너뛴다. 암호 오류·손상(ZipException)이나 zip slip은 그대로 중단
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            { Failed(notes, ref fails, name, ex); }
        }
    }

    static void ExtractTar(string path, string? dst, ICollection<string>? members, IProgress<double>? prog,
                           List<string> notes, string? zone, CancellationToken ct)
    {
        using var fs = File.OpenRead(path);
        using var tar = new TarInputStream(new DecompressionStream(fs), Encoding.UTF8);
        double len = Math.Max(1, fs.Length); int fails = 0;
        TarEntry? t;
        while ((t = tar.GetNextEntry()) != null)
        {
            ct.ThrowIfCancellationRequested();
            var name = Norm(t.Name);
            if (Sel(name, members))
            {
                try
                {
                    if (t.IsDirectory) MakeDir(dst, name, notes);
                    else Write(dst, name, t.ModTime.ToLocalTime(), zone, notes, o => Copy(tar, o, ct, -1, _ => prog?.Report(fs.Position * 100 / len)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
                { Failed(notes, ref fails, name, ex); }
            }
            prog?.Report(fs.Position * 100 / len);
        }
    }

    // 윈도우에서 못 쓰는 문자(: ? * 등), 예약 이름(CON 등), 끝의 점·공백은 바꾼다. ':'를 그대로 두면 숨은 스트림으로 써진다
    static string Safe(string seg)
    {
        if (seg is "" or "." or "..") return seg;   // ".."는 아래 zip slip 검사에서 걸러진다
        var s = new string(seg.Select(c => c < 32 || Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c).ToArray()).TrimEnd(' ', '.');
        if (s.Length == 0) s = "_";
        return Reserved.Contains(s.Split('.')[0]) ? "_" + s : s;
    }

    // 압축 파일 안의 경로가 풀 위치 밖을 가리키면(zip slip) 거부한다
    static string Target(string dst, string name, List<string> notes)
    {
        var safe = string.Join("/", name.Split('/').Select(Safe));
        if (safe != name) notes.Add($"이름 변경: {name} → {safe}");
        var root = Path.GetFullPath(dst).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, safe));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"잘못된 경로: {name}");
        return full;
    }

    static void MakeDir(string? dst, string name, List<string> notes)
    {
        if (dst != null) Directory.CreateDirectory(Target(dst, name, notes));
    }

    static void Write(string? dst, string name, DateTime mtime, string? zone, List<string> notes, Action<Stream> fill)
    {
        if (dst == null) { fill(Stream.Null); return; }
        var t = Target(dst, name, notes);
        Directory.CreateDirectory(Path.GetDirectoryName(t)!);
        using (var o = File.Create(t)) fill(o);
        try { File.SetLastWriteTime(t, mtime); } catch { /* 시간 설정 실패는 무시 */ }
        // 인터넷에서 받은 압축 파일이면 푼 파일에도 같은 표시(Zone.Identifier)를 붙여 SmartScreen 보호를 유지한다
        if (zone != null) try { File.WriteAllText(t + ":Zone.Identifier", zone); } catch { /* NTFS가 아니면 무시 */ }
    }

    static string? Zone(string archive)
    {
        try { return File.ReadAllText(archive + ":Zone.Identifier"); } catch { return null; }
    }

    #endregion

    #region 압축

    /// <summary>dst 확장자가 .zip이면 zip(암호가 있으면 AES-256), 아니면 tar.zst. 중간에 실패하거나 취소하면 반쯤 만든 파일은 지운다.</summary>
    /// <returns>사용 중이라 건너뛴 파일, 따라가지 않은 링크 폴더 등 알릴 내용</returns>
    public static List<string> Compress(IReadOnlyList<string> srcs, string dst, int level,
                                        string? pwd = null, IProgress<double>? prog = null, CancellationToken ct = default)
    {
        var notes = new List<string>();
        var items = Walk(srcs, notes);
        long total = Math.Max(1, items.Where(i => !i.Dir).Sum(i => SizeOf(i.Path)));
        var tmp = dst + ".part";   // 다 만든 뒤에 이름을 바꾼다. 도중에 죽어도 dst에는 깨진 파일이 생기지 않는다
        try
        {
            if (!IsZip(dst)) TarZst(items, tmp, Math.Clamp(level, 1, 19), total, prog, notes, ct);
            else if (string.IsNullOrEmpty(pwd) && items.Count <= 65535 && !items.Any(i => !i.Dir && SizeOf(i.Path) >= BigFileBytes))
                ZipParallel(items, tmp, Math.Clamp(level, 1, 9), total, prog, notes, ct);
            // ponytail: 큰 파일이나 암호가 있으면 단일 스레드 스트리밍. 큰 파일만 따로 스트리밍하는 하이브리드로 병렬을 유지할 수 있다
            else ZipStream(items, tmp, Math.Clamp(level, 1, 9), string.IsNullOrEmpty(pwd) ? null : pwd, total, prog, notes, ct);
            File.Move(tmp, dst, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* 지우지 못해도 원래 오류를 우선한다 */ }
            throw;
        }
        return notes;
    }

    static long SizeOf(string p)
    {
        try { return new FileInfo(p).Length; } catch { return 0; }
    }

    // 다른 프로그램이 쓰는 중인 파일도 읽을 수 있게 열고, 그래도 안 되면 건너뛰며 알린다
    static FileStream? TryOpen(string path, List<string> notes)
    {
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lock (notes) notes.Add($"건너뜀: {path} ({e.Message.Split('\n')[0]})");
            return null;
        }
    }

    // 디렉터리 링크(정션·심볼릭 링크)는 따라가지 않는다. 자기 자신을 가리키는 링크에서 끝없이 돌기 때문
    static List<Item> Walk(IReadOnlyList<string> srcs, List<string> notes)
    {
        var r = new List<Item>();
        foreach (var raw in srcs)
        {
            var s = Path.GetFullPath(raw).TrimEnd('\\', '/'); var b = Path.GetFileName(s);
            if (Directory.Exists(s)) { r.Add(new Item(s, b, true)); WalkDir(s, b, r, notes); }
            else r.Add(new Item(s, b, false));
        }
        return r;
    }

    static void WalkDir(string dir, string prefix, List<Item> r, List<string> notes)
    {
        foreach (var p in Directory.EnumerateFileSystemEntries(dir, "*", Flat))
        {
            var name = prefix + "/" + Path.GetFileName(p);
            if (!Directory.Exists(p)) { r.Add(new Item(p, name, false)); continue; }
            if (new DirectoryInfo(p).LinkTarget != null) { notes.Add($"건너뜀: {p} (링크 폴더)"); continue; }   // 클라우드 자리표시자는 LinkTarget이 null이라 그대로 들어간다
            r.Add(new Item(p, name, true));
            WalkDir(p, name, r, notes);
        }
    }

    static void Copy(Stream src, Stream dst, CancellationToken ct, long limit = -1, Action<long>? onBytes = null)
    {
        var buf = new byte[1 << 20]; long left = limit;
        while (left != 0)
        {
            ct.ThrowIfCancellationRequested();
            int r = src.Read(buf, 0, left < 0 ? buf.Length : (int)Math.Min(buf.Length, left));
            if (r <= 0) break;
            dst.Write(buf, 0, r);
            if (left > 0) left -= r;
            onBytes?.Invoke(r);
        }
    }

    static void TarZst(List<Item> items, string output, int level, long total, IProgress<double>? prog,
                       List<string> notes, CancellationToken ct)
    {
        long done = 0;
        using var fs = File.Create(output);
        using var z = new ParallelZstdStream(fs, level);
        var tar = new TarOutputStream(z, Encoding.UTF8);
        try
        {
            foreach (var it in items)
            {
                ct.ThrowIfCancellationRequested();
                if (it.Dir)
                {
                    var d = TarEntry.CreateTarEntry(it.Name + "/");
                    d.ModTime = Directory.GetLastWriteTimeUtc(it.Path);
                    tar.PutNextEntry(d); tar.CloseEntry();
                    continue;
                }
                using var f = TryOpen(it.Path, notes);
                if (f == null) continue;
                var e = TarEntry.CreateTarEntry(it.Name);
                long len = f.Length;   // tar 머리에 크기를 먼저 적어야 해서, 읽는 동안 파일이 늘어나도 이 크기까지만 담는다
                e.Size = len; e.ModTime = File.GetLastWriteTimeUtc(it.Path);
                tar.PutNextEntry(e);
                Copy(f, tar, ct, len, n => { done += n; prog?.Report(done * 100.0 / total); });
                tar.CloseEntry();
            }
        }
        catch
        {
            // 항목을 쓰던 중이면 tar를 닫을 때 "크기가 안 맞는다"는 예외가 나서 진짜 원인(취소 등)을 덮어쓴다
            try { tar.Dispose(); } catch { /* 원래 예외를 우선한다 */ }
            throw;
        }
        tar.Dispose();   // 정상 종료: tar 끝 표시를 쓰고 z·fs까지 닫는다
    }

    // 파일별 병렬 deflate, 기록은 순서대로. 압축 결과를 (코어 수×2)개 파일만큼 메모리에 두므로 큰 파일은 이 경로를 쓰지 않는다.
    static void ZipParallel(List<Item> items, string output, int level, long total, IProgress<double>? prog,
                            List<string> notes, CancellationToken ct)
    {
        int n = Environment.ProcessorCount; long done = 0; int written = 0;
        var q = new Queue<(Item It, Task<(uint Crc, long Size, byte[]? Data)> Task)>();
        using var en = items.GetEnumerator();
        (uint, long, byte[]?) Job(Item x) => x.Dir ? (0u, 0L, Array.Empty<byte>()) : Deflate(x.Path, level, notes, ct);
        void Feed()
        {
            while (q.Count < 2 * n && en.MoveNext()) { var x = en.Current; q.Enqueue((x, Task.Run(() => Job(x)))); }
        }

        using var fs = File.Create(output);
        using var w = new BinaryWriter(fs);
        using var cd = new MemoryStream();
        using var cw = new BinaryWriter(cd);
        Feed();
        while (q.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (x, task) = q.Dequeue(); Feed();
            var (crc, size, data) = task.GetAwaiter().GetResult();
            if (data == null) continue;   // 사용 중이라 건너뛴 파일
            var name = Encoding.UTF8.GetBytes(x.Dir ? x.Name + "/" : x.Name);
            // 폴더와 빈 파일은 데이터 없이 저장(stored). 빈 파일을 deflate로 두면 일부 해제기가 EOF 오류를 낸다
            ushort method = (ushort)(x.Dir || size == 0 ? 0 : 8);
            if (method == 0) data = Array.Empty<byte>();
            var (dt, dd) = Dos(x.Dir ? Directory.GetLastWriteTime(x.Path) : File.GetLastWriteTime(x.Path));
            long off = fs.Position;

            w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0x800); w.Write(method); w.Write(dt); w.Write(dd);
            w.Write(crc); w.Write((uint)data.Length); w.Write((uint)size); w.Write((ushort)name.Length); w.Write((ushort)0);
            w.Write(name); w.Write(data);

            cw.Write(0x02014b50u); cw.Write((ushort)20); cw.Write((ushort)20); cw.Write((ushort)0x800); cw.Write(method);
            cw.Write(dt); cw.Write(dd); cw.Write(crc); cw.Write((uint)data.Length); cw.Write((uint)size);
            cw.Write((ushort)name.Length); cw.Write((ushort)0); cw.Write((ushort)0); cw.Write((ushort)0); cw.Write((ushort)0);
            cw.Write(x.Dir ? 0x10u : 0u); cw.Write((uint)off); cw.Write(name);

            written++; done += size; prog?.Report(done * 100.0 / total);
        }
        long cdStart = fs.Position;
        cd.WriteTo(fs);
        w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)written); w.Write((ushort)written);
        w.Write((uint)cd.Length); w.Write((uint)cdStart); w.Write((ushort)0);
    }

    static (uint, long, byte[]?) Deflate(string path, int level, List<string> notes, CancellationToken ct)
    {
        using var f = TryOpen(path, notes);
        if (f == null) return (0, 0, null);
        var crc = new Crc32(); long size = 0; var ms = new MemoryStream();
        using (var def = new DeflateStream(ms, new ZLibCompressionOptions { CompressionLevel = level }, leaveOpen: true))
        {
            var buf = new byte[1 << 20]; int r;
            while ((r = f.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                crc.Update(new ArraySegment<byte>(buf, 0, r)); size += r; def.Write(buf, 0, r);
            }
        }
        return ((uint)crc.Value, size, ms.ToArray());
    }

    static (ushort Time, ushort Date) Dos(DateTime d)
    {
        if (d.Year < 1980) d = new DateTime(1980, 1, 1);
        return ((ushort)(d.Hour << 11 | d.Minute << 5 | d.Second / 2), (ushort)((d.Year - 1980) << 9 | d.Month << 5 | d.Day));
    }

    // 스트리밍 zip(zip64 자동). 암호가 있으면 AES-256. ponytail: 단일 스레드, 암호 zip은 빈 폴더 제외.
    static void ZipStream(List<Item> items, string output, int level, string? pwd, long total, IProgress<double>? prog,
                          List<string> notes, CancellationToken ct)
    {
        long done = 0;
        using var fs = File.Create(output);
        using var zs = new ZipOutputStream(fs);
        if (pwd != null) zs.Password = pwd;
        zs.SetLevel(level);
        foreach (var it in items)
        {
            ct.ThrowIfCancellationRequested();
            if (it.Dir)
            {
                if (pwd != null) continue;
                zs.PutNextEntry(new ZipEntry(it.Name + "/") { DateTime = Directory.GetLastWriteTime(it.Path), IsUnicodeText = true });
                zs.CloseEntry();
                continue;
            }
            using var f = TryOpen(it.Path, notes);
            if (f == null) continue;
            var e = new ZipEntry(it.Name) { DateTime = File.GetLastWriteTime(it.Path), IsUnicodeText = true };
            if (pwd != null) e.AESKeySize = 256;
            zs.PutNextEntry(e);
            Copy(f, zs, ct, -1, n => { done += n; prog?.Report(done * 100.0 / total); });
            zs.CloseEntry();
        }
    }
    #endregion
}

/// <summary>쓰기 전용 스트림. 4MB 블록마다 독립 zstd 프레임으로 병렬 압축해 순서대로 기록한다.
/// zstd 프레임을 이어 붙인 것도 유효한 zstd 스트림이라 일반 해제기로 풀린다. 블록 경계에서 중복 탐색이 끊겨 압축률이 약간 낮다.</summary>
sealed class ParallelZstdStream : Stream
{
    const int Block = 4 << 20;
    readonly Stream _out; readonly int _level, _max = Environment.ProcessorCount * 2;
    readonly Queue<Task<byte[]>> _q = new();
    byte[] _buf = new byte[Block]; int _n; bool _closed;

    public ParallelZstdStream(Stream output, int level) { _out = output; _level = level; }

    public override void Write(byte[] b, int o, int c)
    {
        while (c > 0)
        {
            int k = Math.Min(c, Block - _n);
            Buffer.BlockCopy(b, o, _buf, _n, k); _n += k; o += k; c -= k;
            if (_n == Block) Submit();
        }
    }

    void Submit()
    {
        var data = _buf; int len = _n; _buf = new byte[Block]; _n = 0;
        _q.Enqueue(Task.Run(() => { using var c = new Compressor(_level); return c.Wrap(data.AsSpan(0, len)).ToArray(); }));
        while (_q.Count >= _max) _out.Write(_q.Dequeue().GetAwaiter().GetResult());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            if (_n > 0) Submit();
            while (_q.Count > 0) _out.Write(_q.Dequeue().GetAwaiter().GetResult());
            _out.Dispose();
        }
        base.Dispose(disposing);
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
    public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
    public override void SetLength(long v) => throw new NotSupportedException();
}
