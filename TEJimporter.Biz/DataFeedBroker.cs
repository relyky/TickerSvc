using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;
using Vista.DbPanda;

namespace TEJimporter.Biz;

/// <summary>
/// 負責 SFTP 傳檔完整流程:從遠端來源目錄下載檔案到本機,
/// 每檔以「下載暫存檔 → 原子換名 → 刪除遠端原檔」方式落地。
/// </summary>
public sealed class DataFeedBroker
{
  private readonly ILogger<DataFeedBroker> _logger;
  private readonly DataFeedOptions _options;

  public DataFeedBroker(ILogger<DataFeedBroker> logger, IOptions<DataFeedOptions> options)
  {
    _logger = logger;
    _options = options.Value;
  }

  /// <summary>
  /// 執行一次傳檔作業。連線/認證失敗會拋例外;成功時回傳統計結果。
  /// </summary>
  public async Task<DataFeedResult> RunAsync(CancellationToken ct)
  {
    // 目的目錄不存在則自動建立
    Directory.CreateDirectory(_options.LocalDestDir);
    
    SftpConnectionOptions? opt = SecretBox.Unbox<SftpConnectionOptions>();
    if (opt is null) throw new SftpConfigurationException("取得SFTP連線設定失敗！請確實依照程序設定。");

    using var client = new SftpClient(opt.Host, opt.Port, opt.Username, opt.Credential);
    // 連線前驗證主機金鑰指紋,防 MITM。須在 Connect() 之前訂閱。
    client.HostKeyReceived += (_, e) => VerifyHostKey(opt.Fingerprint, e);
    await client.ConnectAsync(ct);
    try
    {
      // 列出來源目錄根目錄的所有檔案(略過 . / .. 與子目錄,不遞迴)
      // ListDirectoryAsync 回傳 IAsyncEnumerable,以 await foreach 列舉並就地過濾
      var files = new List<ISftpFile>();
      await foreach (var entry in client.ListDirectoryAsync(_options.RemoteSourceDir, ct))
      {
        if (entry.IsRegularFile)
          files.Add(entry);
      }

      if (files.Count == 0)
      {
        _logger.LogInformation("SFTP 來源目錄 {Dir} 無檔可傳。", _options.RemoteSourceDir);
        return new DataFeedResult(0, 0, Array.Empty<string>());
      }

      // 主檔名以 _del 結尾者優先傳送(穩定排序,整組提前)
      var ordered = OrderByDelPriority(files, f => f.Name);

      var success = 0;
      var failed = new List<string>();
      foreach (var file in ordered)
      {
        ct.ThrowIfCancellationRequested();
        try
        {
          await DownloadThenRemoveAsync(client, file, ct);
          success++;
        }
        catch (OperationCanceledException)
        {
          // 取消屬整批中止,往外拋,不視為單檔失敗
          throw;
        }
        catch (Exception ex)
        {
          // 單檔失敗:記錯誤、保留遠端原檔、繼續處理其他檔
          failed.Add(file.Name);
          _logger.LogError(ex, "下載 {File} 失敗,保留遠端原檔,繼續處理其他檔。", file.Name);
        }
      }

      _logger.LogInformation("SFTP 傳檔完成:成功 {Success} 筆,失敗 {Failure} 筆。",
        success, failed.Count);
      return new DataFeedResult(success, failed.Count, failed);
    }
    finally
    {
      client.Disconnect();
    }
  }

  /// <summary>
  /// 下載單一遠端檔到本機暫存檔,完整落地後原子換名,再刪除遠端原檔。
  /// </summary>
  private async Task DownloadThenRemoveAsync(SftpClient client, ISftpFile file, CancellationToken ct)
  {
    var finalPath = Path.Combine(_options.LocalDestDir, file.Name);
    var tmpPath = finalPath + ".tmp";

    try
    {
      // 下載到暫存檔(以區塊範圍確保串流關閉後才換名)
      await using (var local = File.Create(tmpPath))
      {
        await client.DownloadFileAsync(file.FullName, local, ct);
      }

      // 原子換名,本機已存在同名正式檔則覆寫
      File.Move(tmpPath, finalPath, overwrite: true);

      // 刪除遠端原檔
      await client.DeleteFileAsync(file.FullName, ct);

      _logger.LogInformation("已下載 {File} → {Dest} 並刪除遠端原檔。", file.Name, finalPath);
    }
    catch
    {
      // 失敗時清掉殘留的暫存檔;遠端原檔保持不動,留待下次重試
      TryDeleteTempFile(tmpPath);
      throw;
    }
  }

  /// <summary>
  /// 盡力清除暫存檔,清除本身失敗只記警告、不影響主流程。
  /// </summary>
  private void TryDeleteTempFile(string tmpPath)
  {
    try
    {
      if (File.Exists(tmpPath))
        File.Delete(tmpPath);
    }
    catch (Exception ex)
    {
      _logger.LogWarning(ex, "清除暫存檔 {Tmp} 失敗。", tmpPath);
    }
  }

  /// <summary>
  /// 將項目依「主檔名以 _del 結尾優先」穩定重排:_del 整組排在最前,
  /// 各組維持輸入原順序(OrderByDescending 為穩定排序)。
  /// </summary>
  public static IReadOnlyList<T> OrderByDelPriority<T>(IEnumerable<T> items, Func<T, string> nameSelector)
    => items.OrderByDescending(i => IsDelPriority(nameSelector(i))).ToList();

  /// <summary>
  /// 判定主檔名(去副檔名)是否以字面 "_del" 結尾(區分大小寫)。
  /// </summary>
  public static bool IsDelPriority(string fileName)
    => Path.GetFileNameWithoutExtension(fileName).EndsWith("_del", StringComparison.Ordinal);

  /// <summary>
  /// HostKeyReceived 事件處理:依設定指紋判定是否信任主機金鑰並記 log。
  /// 未設定指紋採 fail-open(記警告仍連線);指紋不符則設 CanTrust=false,
  /// 由 SSH.NET 於金鑰交換時拋 SshConnectionException 中止連線。
  /// </summary>
  private void VerifyHostKey(string? expectedFingerprint, HostKeyEventArgs e)
  {
    switch (EvaluateHostKey(expectedFingerprint, e.FingerPrintSHA256))
    {
      case HostKeyDecision.NotConfigured:
        _logger.LogWarning("未設定 SFTP 主機金鑰指紋,略過驗證(MITM 風險)。"
          + "實際 SHA256:{FingerPrintSHA256};請設定 Fingerprint。", e.FingerPrintSHA256);
        e.CanTrust = true;
        break;
      case HostKeyDecision.Match:
        e.CanTrust = true;
        break;
      case HostKeyDecision.Mismatch:
        _logger.LogError("SFTP 主機金鑰指紋不符,中止連線。實際 SHA256:{Fingerprint}。", e.FingerPrintSHA256);
        e.CanTrust = false;
        break;
    }
  }

  /// <summary>主機金鑰指紋比對結果。</summary>
  public enum HostKeyDecision { NotConfigured, Match, Mismatch }

  /// <summary>
  /// 純函式:比對預期與實際的 SHA256 指紋。預期值會 trim、容許並剝除 "SHA256:" 前綴;
  /// 空值回 <see cref="HostKeyDecision.NotConfigured"/>,其餘以 Ordinal 比對。
  /// </summary>
  public static HostKeyDecision EvaluateHostKey(string? expected, string actualSha256)
  {
    var e = expected?.Trim();
    if (e is not null && e.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
      e = e["SHA256:".Length..].Trim();

    if (string.IsNullOrEmpty(e))
      return HostKeyDecision.NotConfigured;

    return string.Equals(actualSha256, e, StringComparison.Ordinal)
      ? HostKeyDecision.Match
      : HostKeyDecision.Mismatch;
  }
}
