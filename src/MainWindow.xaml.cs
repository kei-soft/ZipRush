// 메인 창: 압축 파일 열기·미리 보기, 풀기, 압축, 드래그앤드롭, 작업 취소를 처리한다.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ZipRush;

public partial class MainWindow : Window
{
    #region 필드·생성자·공용 핸들러
    static readonly string[] Risky = { ".exe", ".bat", ".cmd", ".com", ".scr", ".msi", ".ps1", ".vbs", ".js", ".lnk", ".jar" };
    static readonly Brush Line = new SolidColorBrush(Color.FromRgb(0xE3, 0xE5, 0xF0));
    string? _path;                  // 지금 열려 있는 압축 파일
    Node? _node;                    // 트리에서 선택한 폴더
    List<Entry> _entries = new();   // 압축 파일의 모든 항목
    List<Row> _files = new();       // 이름 검색용: 압축 파일 안의 모든 파일
    CancellationTokenSource? _cts;  // 작업 중일 때만 있다
    bool _closeWhenIdle;            // 작업 중에 창을 닫으면, 취소가 끝난 뒤에 닫는다

    public MainWindow(string? open)
    {
        InitializeComponent();
        VersionText.Text = "v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        Loaded += (_, _) => DefaultBanner.Visibility = Defaults.IsZipDefault() ? Visibility.Collapsed : Visibility.Visible;
        Closing += (_, e) => { if (_cts != null) { e.Cancel = true; _closeWhenIdle = true; _cts.Cancel(); } };
        if (open != null) Loaded += async (_, _) => await OpenArchive(open);
    }

    void OnSetDefault(object sender, RoutedEventArgs e) => Defaults.OpenSettings();

    void OnDismissBanner(object sender, RoutedEventArgs e) => DefaultBanner.Visibility = Visibility.Collapsed;

    void OnCancel(object sender, RoutedEventArgs e)
    {
        CancelBtn.IsEnabled = false; StatusText.Text = "취소하는 중...";
        _cts?.Cancel();
    }

    #endregion

    #region 열기 / 목록

    async Task OpenArchive(string path)
    {
        if (!File.Exists(path)) return;
        SetBusy(true, "목록 읽는 중...", indeterminate: true, cancellable: false);
        try
        {
            var entries = await Task.Run(() => Archive.List(path));
            var root = Node.Build(Path.GetFileName(path), entries);
            _path = path; _entries = entries; Title = $"{Path.GetFileName(path)} - ZipRush";
            _files = entries.Where(e => !e.IsDir).Select(Row.ForFile).ToList();
            Filter.Text = "";
            Tree.ItemsSource = new[] { root };
            root.IsSelected = true;
            Hint.Visibility = Visibility.Collapsed;
            TitleText.Text = Path.GetFileName(path);
            SubText.Text = $"{path}   ·   파일 {_files.Count:N0}개   ·   원본 {entries.Sum(e => e.Size):N0} 바이트";
            StatusText.Text = "열기 완료";
        }
        catch (Exception ex) { Fail(ex); }
        finally { SetBusy(false); }
    }

    void OnTreeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is Node n) { _node = n; ShowRows(); }
    }

    void OnFilter(object sender, TextChangedEventArgs e) => ShowRows();

    // 검색어가 있으면 압축 파일 전체에서 찾고, 없으면 선택한 폴더의 내용을 보여 준다
    void ShowRows()
    {
        var q = Filter.Text.Trim();
        IEnumerable<Row> rows = q.Length > 0
            ? _files.Where(r => r.FullName.Contains(q, StringComparison.OrdinalIgnoreCase))
            : _node?.Rows ?? Enumerable.Empty<Row>();
        List.ItemsSource = rows.OrderByDescending(r => r.IsDir).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    async void OnListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // 머리글이나 빈 곳을 더블클릭한 경우는 무시
        if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is not DataGridRow) return;
        if (List.SelectedItem is not Row r || _path == null) return;
        if (r.IsDir) { r.Node!.IsSelected = true; return; }   // 폴더는 트리에서 그 칸으로 이동

        if (Risky.Contains(Path.GetExtension(r.Name).ToLowerInvariant()) &&
            MessageBox.Show(this, $"'{r.Name}'은(는) 실행 파일일 수 있습니다. 압축을 풀어 실행할까요?", "ZipRush",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var pwd = AskPassword(); if (pwd == "") return;
        var tmp = Path.Combine(Path.GetTempPath(), "ZipRush", Guid.NewGuid().ToString("N")[..8]);
        if (await Run("열기", (p, ct) => Archive.Extract(_path, tmp, new[] { r.FullName }, pwd, p, ct)))
        {
            // 풀리지 못한 항목이 있으면(이름 변경 등) 실제 파일 이름이 다를 수 있어 찾아서 연다
            var target = Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories).FirstOrDefault();
            if (target != null) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
    }

    #endregion

    #region 사이드바

    async void OnOpen(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "압축 파일|*.zip;*.zst|모든 파일|*.*" };
        if (d.ShowDialog(this) == true) await OpenArchive(d.FileName);
    }

    void OnNew(object sender, RoutedEventArgs e)
    {
        NewBtn.ContextMenu.PlacementTarget = NewBtn;
        NewBtn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
        NewBtn.ContextMenu.IsOpen = true;
    }

    async void OnNewFiles(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Multiselect = true, Title = "압축할 파일 선택" };
        if (d.ShowDialog(this) == true) await Compress(d.FileNames);
    }

    async void OnNewFolder(object sender, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "압축할 폴더 선택" };
        if (d.ShowDialog(this) == true) await Compress(new[] { d.FolderName });
    }

    async void OnExtract(object sender, RoutedEventArgs e)
    {
        if (_path == null) { OnOpen(sender, e); return; }
        var d = new OpenFolderDialog { Title = "풀 위치 선택", InitialDirectory = Path.GetDirectoryName(_path) };
        if (d.ShowDialog(this) != true) return;
        var members = List.SelectedItems.Cast<Row>().Select(r => r.FullName).ToList();   // 선택이 없으면 전체
        var sel = members.Count > 0 ? members : null;
        int clash = Archive.CountExisting(_entries, d.FolderName, sel);
        if (clash > 0 && MessageBox.Show(this, $"같은 이름의 파일 {clash:N0}개가 이미 있습니다. 덮어쓸까요?", "ZipRush",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var pwd = AskPassword(); if (pwd == "") return;
        await Run("압축 풀기", (p, ct) => Archive.Extract(_path, d.FolderName, sel, pwd, p, ct));
    }

    async void OnTest(object sender, RoutedEventArgs e)
    {
        if (_path == null) { OnOpen(sender, e); return; }
        var pwd = AskPassword(); if (pwd == "") return;
        if (await Run("검사", (p, ct) => Archive.Extract(_path, null, null, pwd, p, ct)))
            MessageBox.Show(this, "오류가 없습니다.", "검사", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion

    #region 압축 / 드래그앤드롭

    void OnDragEnter(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        Card.BorderBrush = (Brush)FindResource("Accent"); Card.BorderThickness = new Thickness(2);
    }

    void OnDragLeave(object sender, DragEventArgs e) { Card.BorderBrush = Line; Card.BorderThickness = new Thickness(1); }

    async void OnDrop(object sender, DragEventArgs e)
    {
        OnDragLeave(sender, e);
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        if (files.Length == 1 && File.Exists(files[0]) && Archive.IsArchive(files[0])) await OpenArchive(files[0]);
        else await Compress(files);
    }

    async Task Compress(IReadOnlyList<string> srcs)
    {
        var dlg = new CompressDialog(this, srcs);
        if (dlg.ShowDialog() != true) return;
        string dest = dlg.Dest; int level = dlg.Level; var pwd = dlg.Password;
        if (await Run("압축", (p, ct) => Archive.Compress(srcs, dest, level, pwd, p, ct))) await OpenArchive(dest);
    }

    #endregion

    #region 공통

    // 암호가 필요하면 묻는다. 불필요하면 null, 취소하면 "" (호출 쪽에서 중단)
    string? AskPassword() =>
        _path != null && Archive.NeedsPassword(_path) ? PasswordDialog.Ask(this, "암호가 걸린 압축 파일입니다. 암호를 입력하세요.") ?? "" : null;

    /// <param name="job">"압축"처럼 뒤에 "중..."·"완료"를 붙여 읽히는 작업 이름</param>
    /// <returns>끝까지 성공했으면 true. 취소하거나 실패하면 false</returns>
    async Task<bool> Run(string job, Func<IProgress<double>, CancellationToken, List<string>> work)
    {
        var sw = Stopwatch.StartNew();
        _cts = new CancellationTokenSource();
        SetBusy(true, $"{job} 중...");
        // Progress는 UI 스레드에서 만들어야 콜백이 UI 스레드로 돌아온다
        var progress = new Progress<double>(v => { Bar.Value = v; StatusText.Text = $"{job} 중... {v:F0}%"; });
        try
        {
            var notes = await Task.Run(() => work(progress, _cts.Token));
            StatusText.Text = $"{job} 완료 ({sw.Elapsed.TotalSeconds:F1}초)" + (notes.Count > 0 ? $" · 알림 {notes.Count:N0}건" : "");
            if (notes.Count > 0)
                MessageBox.Show(this, Messages.Summarize(notes), "ZipRush", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
        catch (OperationCanceledException) { StatusText.Text = $"{job} 취소됨"; return false; }
        catch (Exception ex) { Fail(ex); return false; }
        finally
        {
            _cts.Dispose(); _cts = null;
            SetBusy(false);
            if (_closeWhenIdle) Close();
        }
    }

    void Fail(Exception ex)
    {
        var msg = Messages.Friendly(ex);
        StatusText.Text = "실패: " + msg.Split('\n')[0];
        MessageBox.Show(this, msg, "ZipRush", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    void SetBusy(bool busy, string? text = null, bool indeterminate = false, bool cancellable = true)
    {
        Toolbar.IsEnabled = !busy; AllowDrop = !busy;
        Bar.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        Bar.IsIndeterminate = busy && indeterminate; Bar.Value = 0;
        CancelBtn.Visibility = busy && cancellable ? Visibility.Visible : Visibility.Collapsed; CancelBtn.IsEnabled = true;
        if (text != null) StatusText.Text = text;
    }
    #endregion
}
