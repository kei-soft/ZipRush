// 압축 엔진 자동 테스트: 왕복(zip·tar.zst·암호 zip), 부분 풀기, 큰 파일 경로, 취소, 사용 중인 파일, 링크 루프, 이름 정리, zip slip.
using System.Diagnostics;
using ICSharpCode.SharpZipLib.Zip;
using ZipRush;

#region 테스트 자료 준비·도우미

var root = Path.Combine(Path.GetTempPath(), "fz_" + Guid.NewGuid().ToString("N")[..6]);
var src = Path.Combine(root, "src");
Directory.CreateDirectory(Path.Combine(src, "sub", "deep"));
var rnd = new Random(1);
for (int i = 0; i < 30; i++)
{
    var dir = i % 3 == 0 ? src : i % 3 == 1 ? Path.Combine(src, "sub") : Path.Combine(src, "sub", "deep");
    var data = new byte[i == 0 ? 12 << 20 : 20_000];   // 0번은 12MB: tar.zst가 여러 프레임이 되게
    for (int j = 0; j < data.Length; j++) data[j] = (byte)('a' + rnd.Next(4));
    File.WriteAllBytes(Path.Combine(dir, $"f{i}.dat"), data);
}
File.WriteAllText(Path.Combine(src, "한글 파일.txt"), "안녕");
File.WriteAllBytes(Path.Combine(src, "empty.txt"), Array.Empty<byte>());                // 빈 파일 (.gitkeep 같은 것)
File.WriteAllBytes(Path.Combine(src, "sub", "empty2.dat"), Array.Empty<byte>());
Directory.CreateDirectory(Path.Combine(src, "many"));
for (int i = 0; i < 3000; i++) File.WriteAllText(Path.Combine(src, "many", $"m{i}.txt"), $"file {i}");   // 파일이 많을 때
const int Files = 31 + 2 + 3000, Dirs = 4;

void Check(bool ok, string msg) { if (!ok) { Console.WriteLine("FAIL " + msg); Environment.Exit(1); } }
void Same(string outDir)
{
    foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
    {
        var g = Path.Combine(outDir, "src", Path.GetRelativePath(src, f));
        Check(File.Exists(g) && File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(g)), $"불일치: {g}");
    }
}
bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }

#endregion

#region 기본 왕복
foreach (var (name, pwd) in new (string, string?)[] { ("a.tar.zst", null), ("b.zip", null), ("c.zip", "pw한글") })
{
    var a = Path.Combine(root, name); var sw = Stopwatch.StartNew();
    var notes = Archive.Compress(new[] { src }, a, 3, pwd);
    var t = sw.Elapsed.TotalSeconds;
    Check(notes.Count == 0, $"{name}: 알릴 내용이 있음 {string.Join("; ", notes)}");
    int want = Files + (pwd == null ? Dirs : 0);   // 암호 zip은 폴더 항목 제외
    Check(Archive.List(a).Count == want, $"{name}: 항목 수 {Archive.List(a).Count} != {want}");
    Check(Archive.NeedsPassword(a) == (pwd != null), $"{name}: 암호 감지");
    var o = Path.Combine(root, "o_" + name); Archive.Extract(a, o, null, pwd); Same(o);
    Archive.Extract(a, null, null, pwd);   // 검사 모드
    Check(Archive.CountExisting(Archive.List(a), o, null) == Files, $"{name}: 덮어쓰기 개수");
    Console.WriteLine($"OK {name,-10} {t:F2}s, {new FileInfo(a).Length / 1e6:F1}MB");
}

foreach (var name in new[] { "a.tar.zst", "b.zip" })   // 부분 풀기: 폴더 하나 + 파일 하나
{
    var o = Path.Combine(root, "p_" + name);
    Archive.Extract(Path.Combine(root, name), o, new[] { "src/sub", "src/f0.dat" });
    var got = Directory.GetFileSystemEntries(Path.Combine(o, "src")).Select(Path.GetFileName).Order().ToArray();
    Check(got.SequenceEqual(new[] { "f0.dat", "sub" }), $"{name}: 부분 풀기 {string.Join(",", got)}");
}
Console.WriteLine("OK 부분 풀기");
Check(Throws<Exception>(() => Archive.Extract(Path.Combine(root, "c.zip"), Path.Combine(root, "bad"), null, "틀림")), "틀린 암호가 통과됨");
Console.WriteLine("OK 틀린 암호 거부");

#endregion

#region 큰 파일 경로(스트리밍 zip64): 기준을 낮춰 강제로 태운다
{
    Archive.BigFileBytes = 1000;
    var a = Path.Combine(root, "big.zip"); Archive.Compress(new[] { src }, a, 3);
    Archive.BigFileBytes = 64L << 20;
    Check(Archive.List(a).Count == Files + Dirs, $"스트리밍 zip 항목 수 {Archive.List(a).Count}");
    var o = Path.Combine(root, "o_big"); Archive.Extract(a, o); Same(o);
    Console.WriteLine("OK 큰 파일(스트리밍) 경로");
}

#endregion

#region 취소하면 깨진 파일이 남지 않는다
foreach (var ext in new[] { ".zip", ".tar.zst" })
{
    var a = Path.Combine(root, "cancel" + ext); var cts = new CancellationTokenSource();
    Check(Throws<OperationCanceledException>(() => Archive.Compress(new[] { src }, a, 3, null, new Cb(_ => cts.Cancel()), cts.Token)), $"{ext}: 취소 안 됨");
    Check(!File.Exists(a) && !File.Exists(a + ".part"), $"{ext}: 취소 후 찌꺼기 남음");
}
Console.WriteLine("OK 취소 (찌꺼기 없음)");

#endregion

#region 다른 프로그램이 쓰는 중인 파일
{
    var c = Path.Combine(root, "C"); Directory.CreateDirectory(c);
    File.WriteAllText(Path.Combine(c, "ok.txt"), "ok");
    using var shared = new FileStream(Path.Combine(c, "shared.log"), FileMode.Create, FileAccess.Write, FileShare.Read);
    shared.Write(new byte[] { 1, 2, 3 }); shared.Flush();
    using var excl = new FileStream(Path.Combine(c, "exclusive.dat"), FileMode.Create, FileAccess.Write, FileShare.None);
    foreach (var ext in new[] { ".zip", ".tar.zst" })
    {
        var a = Path.Combine(root, "C" + ext);
        var notes = Archive.Compress(new[] { c }, a, 3);
        var names = Archive.List(a).Where(e => !e.IsDir).Select(e => e.Name.Split('/').Last()).Order().ToArray();
        Check(names.SequenceEqual(new[] { "ok.txt", "shared.log" }), $"{ext}: 사용 중 파일 처리 {string.Join(",", names)}");
        Check(notes.Count == 1 && notes[0].Contains("exclusive.dat"), $"{ext}: 건너뜀 안내 {string.Join(";", notes)}");
    }
    Console.WriteLine("OK 사용 중인 파일 (읽기 공유는 담고, 독점은 건너뜀)");
}

#endregion

#region 링크 루프
{
    var a = Path.Combine(root, "A"); Directory.CreateDirectory(a); File.WriteAllText(Path.Combine(a, "f.txt"), "x");
    Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{Path.Combine(a, "loop")}\" \"{a}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
    var z = Path.Combine(root, "A.zip"); List<string> notes = new();
    var t = Task.Run(() => notes = Archive.Compress(new[] { a }, z, 3));
    Check(t.Wait(20000), "링크 루프에서 끝나지 않음");
    Check(Archive.List(z).Count == 2 && notes.Any(n => n.Contains("링크 폴더")), $"링크 루프 결과 {Archive.List(z).Count}개, {string.Join(";", notes)}");
    Directory.Delete(Path.Combine(a, "loop"));   // 링크만 지운다
    Console.WriteLine("OK 링크 루프");
}

#endregion

#region 못 쓰는 이름 · zip slip · 인터넷 표시
{
    var z = Path.Combine(root, "D.zip");
    using (var fs = File.Create(z)) using (var zs = new ZipOutputStream(fs))
        foreach (var n in new[] { "first.txt", "bad:name.txt", "q?.txt", "CON.txt", "dots.", "last.txt" })
        { zs.PutNextEntry(new ZipEntry(n)); zs.Write(new byte[] { 65 }); zs.CloseEntry(); }
    File.WriteAllText(z + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");   // 인터넷에서 받은 파일 표시
    var dst = Path.Combine(root, "D_out"); var notes = Archive.Extract(z, dst);
    var got = Directory.GetFiles(dst).Select(Path.GetFileName).Order().ToArray();
    Check(got.SequenceEqual(new[] { "_CON.txt", "bad_name.txt", "dots", "first.txt", "last.txt", "q_.txt" }), $"이름 정리 결과 {string.Join(",", got)}");
    Check(notes.Count(n => n.StartsWith("이름 변경")) == 4, $"이름 변경 안내 {notes.Count}");
    Check(File.ReadAllText(Path.Combine(dst, "last.txt") + ":Zone.Identifier").Contains("ZoneId=3"), "인터넷 표시가 풀린 파일에 전달되지 않음");

    var s = Path.Combine(root, "S.zip");
    using (var fs = File.Create(s)) using (var zs = new ZipOutputStream(fs))
        foreach (var n in new[] { "ok.txt", "../evil.txt" }) { zs.PutNextEntry(new ZipEntry(n)); zs.Write(new byte[] { 65 }); zs.CloseEntry(); }
    Check(Throws<InvalidDataException>(() => Archive.Extract(s, Path.Combine(root, "S_out"))), "zip slip이 막히지 않음");
    Check(!File.Exists(Path.Combine(root, "evil.txt")), "zip slip 파일이 밖에 생김");
    Console.WriteLine("OK 못 쓰는 이름 정리, 인터넷 표시 전달, zip slip 차단");
}

#endregion

Directory.Delete(root, true);
Console.WriteLine("ALL OK");

// 진행률을 받는 즉시 실행하는 테스트용 콜백(취소 시점을 정확히 잡기 위해 Progress<T> 대신 쓴다)
sealed class Cb(Action<double> a) : IProgress<double> { public void Report(double v) => a(v); }
