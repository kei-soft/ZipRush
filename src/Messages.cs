// 사용자에게 보여 줄 한국어 메시지 변환: 예외 원문 -> 쉬운 문장, 알림 목록 요약.
using ICSharpCode.SharpZipLib;

namespace ZipRush;

/// <summary>예외 원문(영어) 대신 사용자가 알아볼 한국어 문장을 만든다</summary>
static class Messages
{
    #region 메시지 변환
    public static string Friendly(Exception ex)
    {
        var m = ex.Message;
        return ex switch
        {
            OperationCanceledException => "취소했습니다.",
            InvalidDataException when m.StartsWith("잘못된 경로") => m + "\n압축 파일이 풀 위치 밖으로 파일을 쓰려고 해서 중단했습니다.",
            _ when m.Contains("password", StringComparison.OrdinalIgnoreCase) => "암호가 틀렸습니다.",
            IOException io when (io.HResult & 0xFFFF) == 112 => "디스크 공간이 부족합니다.",
            PathTooLongException => "경로가 너무 깁니다.",
            UnauthorizedAccessException => $"접근 권한이 없거나 읽기 전용 파일입니다.\n({m})",
            FileNotFoundException or DirectoryNotFoundException => $"파일이나 폴더를 찾을 수 없습니다.\n({m})",
            InvalidDataException or SharpZipBaseException => $"압축 파일이 손상되었거나 끝까지 받아지지 않았습니다.\n({m})",
            _ => m,
        };
    }

    /// <summary>건너뛰었거나 이름을 바꾼 항목을 대화상자에 담을 만큼만 요약한다</summary>
    public static string Summarize(List<string> notes, int max = 8)
    {
        var lines = notes.Take(max).Select(n => "· " + n);
        var rest = notes.Count - max;
        return $"다음 {notes.Count:N0}건을 알려 드립니다.\n\n" + string.Join("\n", lines) + (rest > 0 ? $"\n… 외 {rest:N0}건" : "");
    }
    #endregion
}
