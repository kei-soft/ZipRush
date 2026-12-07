// 기본 앱 설정 도우미: .zip이 ZipRush로 열리는지 확인하고 Windows 기본 앱 설정 화면을 연다.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ZipRush;

/// <summary>Windows 10/11은 프로그램이 스스로 기본 앱이 되는 것을 막는다. 사용자가 설정 화면에서 직접 고르게 안내한다.</summary>
static class Defaults
{
    #region 기본 앱 설정
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(int flags, int str, string assoc, string? extra, StringBuilder? output, ref int len);

    /// <summary>지금 .zip을 더블클릭하면 ZipRush가 열리는가</summary>
    public static bool IsZipDefault()
    {
        var sb = new StringBuilder(520); int n = sb.Capacity;
        return AssocQueryString(0, 2 /* ASSOCSTR_EXECUTABLE */, ".zip", null, sb, ref n) == 0
            && sb.ToString().EndsWith("ZipRush.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>설정 > 앱 > 기본 앱 > ZipRush 화면</summary>
    public static void OpenSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=ZipRush") { UseShellExecute = true });
    #endregion
}
