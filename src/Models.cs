// 화면 모델: 왼쪽 폴더 트리의 노드(Node)와 오른쪽 파일 목록의 한 줄(Row).
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;

namespace ZipRush;

/// <summary>왼쪽 트리의 폴더 한 칸. Rows는 그 폴더 바로 아래 항목들(오른쪽 목록)</summary>
public sealed class Node : INotifyPropertyChanged
{
    #region 트리 노드(왼쪽 폴더 트리)
    static readonly Brush Yellow = Frozen(0xFF, 0xC8, 0x3D), Blue = Frozen(0x0A, 0x6F, 0xD8);
    internal static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    bool _expanded, _selected;
    public Node(string name, string path) { Name = name; Path = path; }
    public string Name { get; }
    public string Path { get; }   // 압축 파일 안의 경로, 루트는 ""
    public string Glyph => "";
    public Brush GlyphBrush => Path.Length == 0 ? Blue : Yellow;
    public ObservableCollection<Node> Children { get; } = new();
    public List<Row> Rows { get; } = new();

    public bool IsExpanded { get => _expanded; set { _expanded = value; Raise(nameof(IsExpanded)); } }
    public bool IsSelected { get => _selected; set { _selected = value; Raise(nameof(IsSelected)); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

    public static Node Build(string archiveName, IEnumerable<Entry> entries)
    {
        var root = new Node(archiveName, "") { IsExpanded = true };
        var dirs = new Dictionary<string, Node> { [""] = root };
        Node Dir(string path)
        {
            if (dirs.TryGetValue(path, out var n)) return n;
            int i = path.LastIndexOf('/');
            var parent = Dir(i < 0 ? "" : path[..i]);
            n = new Node(path[(i + 1)..], path); dirs[path] = n;
            parent.Children.Add(n); parent.Rows.Add(Row.ForDir(n, null));
            return n;
        }
        foreach (var e in entries)
        {
            if (e.IsDir)
            {
                var n = Dir(e.Name);   // 이미 있으면 날짜만 채운다
                var row = dirs[n.Path.Contains('/') ? n.Path[..n.Path.LastIndexOf('/')] : ""].Rows.First(r => r.Node == n);
                row.Modified = Row.Date(e.Modified);
            }
            else
            {
                int i = e.Name.LastIndexOf('/');
                Dir(i < 0 ? "" : e.Name[..i]).Rows.Add(Row.ForFile(e));
            }
        }
        return root;
    }
    #endregion
}

/// <summary>오른쪽 목록의 한 줄</summary>
public sealed class Row
{
    #region 목록 한 줄(오른쪽 목록)
    static readonly CultureInfo Ko = CultureInfo.GetCultureInfo("ko-KR");
    public string Name { get; init; } = "";
    public string FullName { get; init; } = "";
    public bool IsDir { get; init; }
    public Node? Node { get; init; }
    public string Packed { get; init; } = "";
    public string Size { get; init; } = "";
    public string Type { get; init; } = "";
    public string Modified { get; set; } = "";
    public string Glyph => IsDir ? "" : "";
    public Brush GlyphBrush => IsDir ? Yellow : Gray;
    static readonly Brush Yellow = Node.Frozen(0xFF, 0xC8, 0x3D), Gray = Node.Frozen(0x6B, 0x7A, 0x8F);

    public static string Date(DateTime d) => d.ToString("yyyy-MM-dd tt h:mm:ss", Ko);

    public static Row ForDir(Node n, DateTime? d) =>
        new() { Name = n.Name, FullName = n.Path, IsDir = true, Node = n, Type = "파일 폴더", Modified = d is { } x ? Date(x) : "" };

    public static Row ForFile(Entry e)
    {
        var name = e.Name[(e.Name.LastIndexOf('/') + 1)..];
        var ext = Path.GetExtension(name);
        return new Row
        {
            Name = name, FullName = e.Name,
            Packed = e.Packed < 0 ? "" : e.Packed.ToString("N0"), Size = e.Size.ToString("N0"),
            Type = ext.Length > 1 ? ext[1..].ToUpperInvariant() + " 파일" : "파일", Modified = Date(e.Modified),
        };
    }
    #endregion
}
