namespace TEJimporter.Biz;

/// <summary>
/// 一次 SFTP 傳檔作業的結果統計。
/// </summary>
/// <param name="SuccessCount">成功下載並完成的檔案數。</param>
/// <param name="FailureCount">下載失敗的檔案數。</param>
/// <param name="FailedFiles">失敗的檔名清單。</param>
public sealed record DataFeedResult(
  int SuccessCount,
  int FailureCount,
  IReadOnlyList<string> FailedFiles);
