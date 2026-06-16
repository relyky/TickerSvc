namespace TEJimporter.Biz;

/// <summary>
/// 資料匯入傳輸設定(公開,對應 appsettings.json 的 DataFeed 區段,維運可調整)。
/// </summary>
public sealed class DataFeedOptions
{
  /// <summary>SFTP 來源目錄(遠端)。</summary>
  public string RemoteSourceDir { get; set; } = "/TEJ/";

  /// <summary>下載目的目錄(本機)。</summary>
  public string LocalDestDir { get; set; } = @"D:\MY_SFTP_DIR";
}
