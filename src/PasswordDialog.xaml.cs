// 암호 입력 창: 암호가 걸린 압축 파일을 열 때 암호를 묻는다.
using System.Windows;

namespace ZipRush;

public partial class PasswordDialog : Window
{
    #region 암호 입력 창
    PasswordDialog(string message)
    {
        InitializeComponent();
        Msg.Text = message;
        Loaded += (_, _) => Box.Focus();
    }

    void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>입력한 암호를 돌려준다. 취소하거나 비워 두면 null</summary>
    public static string? Ask(Window? owner, string message)
    {
        var d = new PasswordDialog(message);
        if (owner != null) d.Owner = owner;
        else { d.WindowStartupLocation = WindowStartupLocation.CenterScreen; d.ShowInTaskbar = true; }
        return d.ShowDialog() == true && d.Box.Password.Length > 0 ? d.Box.Password : null;
    }
    #endregion
}
