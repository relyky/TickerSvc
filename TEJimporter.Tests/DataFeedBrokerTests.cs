using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Renci.SshNet;
using TEJimporter.Biz;

namespace TEJimporter.Tests;

/// <summary>
/// DataFeedBroker.RunAsync 的整合測試,需本機測試 SFTP server 執行中
/// (127.0.0.1:22、sa/12345678,且存在 /TEJ/ 目錄)。
/// 測試自上傳 fixture,故可重複執行。
/// </summary>
public class DataFeedBrokerTests
{
  // 與 Biz 的 internal SftpConnectionOptions 常數一致;此處重述供 Arrange 上傳使用。
  private const string Host = "127.0.0.1";
  private const int Port = 22;
  private const string Username = "sa";
  private const string Password = "12345678";

  private const string RemoteDir = "/TEJ/";
  private const string LocalDir = @"D:\MY_SFTP_DIR";

  [Fact]
  public async Task RunAsync_DownloadsAllRemoteFilesThenClearsRemote()
  {
    var fixtures = new Dictionary<string, string>
    {
      ["tej_test_a.txt"] = "TEJ 測試檔 A 內容 / content-A",
      ["tej_test_b.txt"] = "TEJ 測試檔 B 內容 / content-B",
      ["tej_test_c_del.txt"] = "TEJ 測試檔 C del 內容 / content-C",
      ["tej_test_d_del.txt"] = "TEJ 測試檔 D del 內容 / content-D",
      ["tej_test_e.txt"] = "TEJ 測試檔 E 內容 / content-E",
    };

    // Arrange:清空遠端 /TEJ/、上傳兩個已知 fixture、清掉本機同名舊檔
    using (var arrange = new SftpClient(Host, Port, Username, Password))
    {
      arrange.Connect();

      foreach (var remote in arrange.ListDirectory(RemoteDir).Where(e => e.IsRegularFile))
        arrange.DeleteFile(remote.FullName);

      foreach (var (name, content) in fixtures)
      {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(content));
        arrange.UploadFile(input, RemoteDir + name);
      }

      arrange.Disconnect();
    }

    foreach (var name in fixtures.Keys)
    {
      var localPath = Path.Combine(LocalDir, name);
      if (File.Exists(localPath)) File.Delete(localPath);
      var tmpPath = localPath + ".tmp";
      if (File.Exists(tmpPath)) File.Delete(tmpPath);
    }

    // Act
    var options = Options.Create(new DataFeedOptions { RemoteSourceDir = RemoteDir, LocalDestDir = LocalDir });
    var logger = new TransferOrderLogger();
    var broker = new DataFeedBroker(logger, options);

    var result = await broker.RunAsync(TestContext.Current.CancellationToken);

    // Assert:統計
    Assert.Equal(fixtures.Count, result.SuccessCount);
    Assert.Equal(0, result.FailureCount);
    Assert.Empty(result.FailedFiles);

    // Assert:每個檔皆落地、內容相符、無殘留 .tmp
    foreach (var (name, content) in fixtures)
    {
      var localPath = Path.Combine(LocalDir, name);
      Assert.True(File.Exists(localPath), $"預期本機應存在 {localPath}");
      Assert.Equal(content, await File.ReadAllTextAsync(localPath, Encoding.UTF8, TestContext.Current.CancellationToken));
      Assert.False(File.Exists(localPath + ".tmp"), $"不應殘留暫存檔 {localPath}.tmp");
    }

    // Assert:遠端原檔已被刪除
    using var verify = new SftpClient(Host, Port, Username, Password);
    verify.Connect();
    Assert.DoesNotContain(verify.ListDirectory(RemoteDir), e => e.IsRegularFile);
    verify.Disconnect();

    // Assert:主檔名以 _del 結尾者優先傳送(_del 整組排在非 _del 之前;
    // 組內順序由 server 的 ListDirectory 決定,故此處只驗「整組提前」)
    var delNames = fixtures.Keys
      .Where(n => Path.GetFileNameWithoutExtension(n).EndsWith("_del", StringComparison.Ordinal))
      .ToHashSet();
    Assert.Equal(fixtures.Count, logger.Downloaded.Count);
    var lastDelIndex = logger.Downloaded.FindLastIndex(delNames.Contains);
    var firstNonDelIndex = logger.Downloaded.FindIndex(n => !delNames.Contains(n));
    Assert.True(lastDelIndex < firstNonDelIndex,
      $"_del 檔應全部優先傳送,實際下載順序:{string.Join(", ", logger.Downloaded)}");
  }

  /// <summary>
  /// 攔截式 ILogger:從 broker 的「已下載 {File}」結構化記錄捕捉實際傳檔順序。
  /// </summary>
  private sealed class TransferOrderLogger : ILogger<DataFeedBroker>
  {
    public List<string> Downloaded { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
      Exception? exception, Func<TState, Exception?, string> formatter)
    {
      if (state is IReadOnlyList<KeyValuePair<string, object?>> values)
        foreach (var kv in values)
          if (kv.Key == "File" && kv.Value is string fileName)
            Downloaded.Add(fileName);
    }
  }
}
