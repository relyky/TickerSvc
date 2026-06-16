namespace TEJimporter.Biz;

/// <summary>
/// SFTP 連線設定取得失敗(機敏檔載入/解析失敗,例如 <c>SecretBox.Unbox</c> 回傳 null)。
/// 語意上代表「設定面」的問題、需人工介入,與傳輸期的連線/單檔失敗區隔,
/// 供上層日後精準 catch 以做差異化處理(如告警、不重試)。
/// </summary>
public sealed class SftpConfigurationException : Exception
{
  public SftpConfigurationException(string message) : base(message) { }

  public SftpConfigurationException(string message, Exception innerException)
    : base(message, innerException) { }
}
