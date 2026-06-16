namespace TEJimporter.Biz;

/// <summary>
/// SFTP 連線設定(機敏)。由 appsecret.json 反序列化而來,欄位對齊該檔。
/// 需 public 且可設值,供外部組件(Vista.DbPanda)反序列化存取。
/// </summary>
sealed class SftpConnectionOptions
{
  public string Host { get; set; } = "";
  public int Port { get; set; }
  public string Username { get; set; } = "";
  public string Credential { get; set; } = "";

  /// <summary>
  /// 預期的主機金鑰 SHA256 指紋(OpenSSH 格式:非填充 base64,可含或不含 "SHA256:" 前綴)。
  /// 空字串代表不驗證(fail-open,僅記警告)。設定後指紋不符即中止連線。
  /// </summary>
  public string Fingerprint { get; set; } = "";
}
