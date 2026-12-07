// 앱 진입점: 명령줄 인자(탐색기 우클릭 메뉴)에 따라 메인 창을 띄우거나, 창 없이 바로 압축·풀기를 실행한다.
using System.IO.Pipes;
using System.Text;
using System.Windows;

namespace ZipRush;

public partial class App : Application
{
    #region 시작(명령줄 인자 분기)
    // 인자: (없음) | <아카이브> | open <아카이브> | x <아카이브>(옆 폴더에 풀기) | xh <아카이브>(여기에 풀기)
    //       | c <경로>(옆에 zip) | cd <경로>(설정 창을 거쳐 압축) | setdefault(기본 앱 설정 화면 열기)
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var a = e.Args;
        if (a.Length == 1 && a[0] == "setdefault") { Defaults.OpenSettings(); Shutdown(); return; }   // 설치 마지막 단계에서 호출
        if (a.Length >= 2 && a[0] is "x" or "xh" or "c" or "cd")
        {
            try { await Cli(a[0], Path.GetFullPath(a[1]).TrimEnd('\\')); }
            catch (Exception ex) { MessageBox.Show(Messages.Friendly(ex), "ZipRush", MessageBoxButton.OK, MessageBoxImage.Error); }
            Shutdown();
            return;
        }
        CleanTemp();
        string? open = a.Length == 1 && Archive.IsArchive(a[0]) ? a[0] : a.Length == 2 && a[0] == "open" ? a[1] : null;
        var w = new MainWindow(open);
        w.Closed += (_, _) => Shutdown();
        w.Show();
    }

    #endregion

    #region 임시 폴더 정리
    // 압축 파일 안의 파일을 더블클릭해 열 때 풀어 둔 임시 폴더를 하루 지나면 지운다 (열려 있는 파일은 지워지지 않고 넘어간다)
    static void CleanTemp()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "ZipRush");
            if (!Directory.Exists(root)) return;
            foreach (var d in Directory.GetDirectories(root))
                if (Directory.GetCreationTime(d) < DateTime.Now.AddDays(-1))
                    try { Directory.Delete(d, true); } catch { /* 사용 중이면 다음에 */ }
        }
        catch { /* 청소 실패는 무시 */ }
    }

    #endregion

    #region 명령줄 처리(우클릭 메뉴 동작)
    // 풀면 덮어쓰게 될 기존 파일 수
    static int Overwrites(string archive, string dst) => Archive.CountExisting(Archive.List(archive), dst, null);

    static async Task Cli(string mode, string path)
    {
        if (mode is "x" or "xh")
        {
            string? pwd = null;
            if (Archive.NeedsPassword(path) && (pwd = PasswordDialog.Ask(null, "암호가 걸린 압축 파일입니다. 암호를 입력하세요.")) == null) return;
            var here = Path.GetDirectoryName(path)!;
            // x: 압축 파일 이름의 폴더에 풀기 / xh: 압축 파일이 있는 이 폴더에 바로 풀기
            var dst = mode == "x" ? Archive.Unique(Path.Combine(here, Archive.StemOf(path))) : here;
            if (mode == "xh" && Overwrites(path, dst) is int n and > 0 &&
                MessageBox.Show($"같은 이름의 파일 {n:N0}개가 이미 있습니다. 덮어쓸까요?", "ZipRush",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await new ProgressWindow().Run("압축 푸는 중", Path.GetFileName(path), (p, ct) => Archive.Extract(path, dst, null, pwd, p, ct));
            return;
        }

        // 탐색기에서 여러 개를 골라 우클릭하면 파일마다 프로세스가 따로 뜬다. 하나로 모아서 zip 하나로 만든다
        var srcs = await Gather(mode, path);
        if (srcs == null) return;   // 다른 프로세스가 대신 압축한다
        string target; int level = 5; string? password = null;
        if (mode == "cd")
        {
            var dlg = new CompressDialog(null, srcs);
            if (dlg.ShowDialog() != true) return;
            target = dlg.Dest; level = dlg.Level; password = dlg.Password;
        }
        else target = Archive.Unique(DefaultBase(srcs), ".zip");   // 바로 압축: 이름 옆에 zip
        await new ProgressWindow().Run("압축 중", Path.GetFileName(target), (p, ct) => Archive.Compress(srcs, target, level, password, p, ct));
    }

    // 하나면 그 이름, 여러 개면 그 폴더 이름
    static string DefaultBase(IReadOnlyList<string> srcs)
    {
        if (srcs.Count == 1) return srcs[0];
        var dir = Path.GetDirectoryName(srcs[0])!;
        var stem = Path.GetFileName(dir.TrimEnd('\\'));
        return Path.Combine(dir, stem.Length > 0 ? stem : "archive");
    }

    #endregion

    #region 여러 파일 모으기(탐색기 다중 선택)
    /// <summary>같은 동작으로 동시에 뜬 프로세스들의 경로를 먼저 뜬 프로세스(leader)가 모은다. leader가 아니면 null</summary>
    static async Task<List<string>?> Gather(string mode, string first)
    {
        using var mutex = new Mutex(true, $"ZipRush.Gather.{mode}", out bool leader);
        var pipe = $"ZipRush.Gather.{mode}.{Environment.UserName}";
        if (!leader)
        {
            try
            {
                using var c = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
                c.Connect(3000);
                using var w = new StreamWriter(c, new UTF8Encoding(false));
                w.WriteLine(first);
                return null;
            }
            catch { return new List<string> { first }; }   // leader가 사라졌으면 혼자 진행
        }

        var all = new List<string> { first };
        var end = DateTime.UtcNow.AddMilliseconds(700);
        while (DateTime.UtcNow < end)
        {
            using var server = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Max(1, (end - DateTime.UtcNow).TotalMilliseconds)));
            try
            {
                await server.WaitForConnectionAsync(cts.Token);
                using var r = new StreamReader(server, Encoding.UTF8);
                var line = await r.ReadLineAsync();
                if (!string.IsNullOrEmpty(line)) all.Add(Path.GetFullPath(line).TrimEnd('\\'));
                end = DateTime.UtcNow.AddMilliseconds(500);   // 새 경로가 오는 동안은 조금씩 더 기다린다
            }
            catch (OperationCanceledException) { break; }
        }
        mutex.ReleaseMutex();
        return all;
    }
    #endregion
}
