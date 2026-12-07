// 압축 설정 창: 파일 이름, 형식(zip/tar.zst), 압축 수준, 암호를 입력받는다.
using System.Windows;
using Microsoft.Win32;

namespace ZipRush;

public partial class CompressDialog : Window
{
    #region 압축 설정 창
    public string Dest => PathBox.Text.Trim();
    public int Level => (int)LevelSlider.Value;
    public string? Password => Pw1.Password.Length > 0 ? Pw1.Password : null;
    readonly bool _ready;

    public CompressDialog(Window? owner, IReadOnlyList<string> srcs)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        else { WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = true; }   // 우클릭으로 단독 실행될 때
        var first = Path.GetFullPath(srcs[0]).TrimEnd('\\');
        var dir = Path.GetDirectoryName(first) ?? first;
        var stem = srcs.Count == 1 ? Path.GetFileName(first)
                 : Path.GetFileName(dir.TrimEnd('\\')) is { Length: > 0 } s ? s : "archive";
        PathBox.Text = Archive.Unique(Path.Combine(dir, stem), ".zip");
        Format.SelectedIndex = 0;
        _ready = true;
    }

    bool IsZip => Format.SelectedIndex == 0;

    void OnFormat(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_ready && PathBox.Text.Length == 0) return;
        var p = PathBox.Text;
        foreach (var ext in new[] { ".tar.zst", ".zst", ".zip" })
            if (p.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) { p = p[..^ext.Length]; break; }
        PathBox.Text = p + (IsZip ? ".zip" : ".tar.zst");
        LevelSlider.Maximum = IsZip ? 9 : 19;
        LevelSlider.Value = IsZip ? 5 : 3;
        Pw1.IsEnabled = Pw2.IsEnabled = IsZip;
        if (!IsZip) Pw1.Password = Pw2.Password = "";
        LevelHint.Text = IsZip ? "낮을수록 빠르고 높을수록 작게 압축됩니다 (암호는 AES-256)"
                               : "tar.zst는 zip보다 훨씬 빠르고 작지만 암호를 걸 수 없고 탐색기에서 열리지 않습니다";
    }

    void OnBrowse(object sender, RoutedEventArgs e)
    {        var d = new SaveFileDialog
        {
            FileName = Path.GetFileName(Dest), InitialDirectory = Path.GetDirectoryName(Dest),
            Filter = IsZip ? "zip 파일|*.zip" : "tar.zst 파일|*.zst", OverwritePrompt = false,
        };
        if (d.ShowDialog(this) == true) PathBox.Text = d.FileName;
    }

    void OnOk(object sender, RoutedEventArgs e)
    {
        if (Dest.Length == 0) { MessageBox.Show(this, "파일 이름을 입력하세요.", "ZipRush"); return; }
        if (Pw1.Password != Pw2.Password) { MessageBox.Show(this, "암호가 서로 다릅니다.", "ZipRush"); return; }
        if (File.Exists(Dest) && MessageBox.Show(this, "같은 이름의 파일이 있습니다. 덮어쓸까요?", "ZipRush",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        DialogResult = true;
    }
    #endregion
}
