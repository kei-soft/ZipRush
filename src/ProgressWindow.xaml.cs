// 진행 창: 우클릭 메뉴로 실행했을 때 뜨는 작은 창. 진행률·경과 시간을 보여 주고 취소를 받는다.
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace ZipRush;

/// <summary>우클릭 메뉴에서 실행했을 때 뜨는 진행 창: 작업 이름, 퍼센트, 경과 시간, 취소</summary>
public partial class ProgressWindow : Window
{
    #region 진행 창
    readonly CancellationTokenSource _cts = new();
    bool _running;

    public ProgressWindow()
    {
        InitializeComponent();
        // 작업이 도는 동안 X로 닫으면 취소로 처리한다. 창만 사라지고 작업이 보이지 않게 계속 도는 일을 막는다
        Closing += (_, e) => { if (_running) { e.Cancel = true; OnCancel(this, new RoutedEventArgs()); } };
    }

    void OnCancel(object sender, RoutedEventArgs e)
    {
        CancelBtn.IsEnabled = false; Heading.Text = "취소하는 중...";
        _cts.Cancel();
    }

    /// <returns>알릴 내용 목록. 취소하거나 실패하면 null</returns>
    public async Task<List<string>?> Run(string label, string name, Func<IProgress<double>, CancellationToken, List<string>> work)
    {
        Heading.Text = label; Sub.Text = name; Show();
        var sw = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Elapsed.Text = $"{sw.Elapsed.TotalSeconds:F1}초";
        timer.Start();
        // Progress는 UI 스레드에서 만들어야 콜백이 UI 스레드로 돌아온다 (Task.Run 안에서 만들면 다른 스레드에서 Bar를 건드려 죽는다)
        var progress = new Progress<double>(v => { Bar.Value = v; Pct.Text = $"{v:F0}%"; });
        List<string>? notes = null; _running = true;
        try
        {
            notes = await Task.Run(() => work(progress, _cts.Token));
            if (notes.Count > 0)
                MessageBox.Show(this, Messages.Summarize(notes), "ZipRush", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) { notes = null; }
        catch (Exception ex)
        {
            notes = null;
            MessageBox.Show(this, Messages.Friendly(ex), "ZipRush", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        _running = false; timer.Stop();
        Close();
        return notes;
    }
    #endregion
}
