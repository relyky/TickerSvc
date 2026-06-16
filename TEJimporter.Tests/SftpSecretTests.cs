using TEJimporter.Biz;
using Vista.DbPanda;

namespace TEJimporter.Tests;

/// <summary>
/// 驗證 SecretBox.Unbox 能把 appsecret 解開成 SftpConnectionOptions。
/// 需 appsecret 機敏檔連結進測試輸出目錄。不需 SFTP server。
/// </summary>
public class SftpSecretTests
{
  [Fact]
  public void Unbox_ReadsSftpConnectionFromAppSecret()
  {
    var conn = SecretBox.Unbox<SftpConnectionOptions>()!;

    Assert.Equal("127.0.0.1", conn.Host);
    Assert.Equal(22, conn.Port);
    Assert.Equal("sa", conn.Username);
    Assert.Equal("12345678", conn.Credential);
  }
}
