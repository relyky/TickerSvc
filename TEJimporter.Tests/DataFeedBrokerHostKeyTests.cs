using TEJimporter.Biz;
using static TEJimporter.Biz.DataFeedBroker;

namespace TEJimporter.Tests;

/// <summary>
/// DataFeedBroker.EvaluateHostKey 的純函式測試(主機金鑰 SHA256 指紋比對)。不需 SFTP server。
/// </summary>
public class DataFeedBrokerHostKeyTests
{
  private const string Actual = "ohD8VZEXGWo6Ez8GSEJQ9WpafgLOtGGQCQo6Og";

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("SHA256:")]      // 僅前綴,剝除後為空
  public void EvaluateHostKey_ReturnsNotConfigured_WhenExpectedBlank(string? expected)
  {
    Assert.Equal(HostKeyDecision.NotConfigured, EvaluateHostKey(expected, Actual));
  }

  [Theory]
  [InlineData("ohD8VZEXGWo6Ez8GSEJQ9WpafgLOtGGQCQo6Og")]   // 完全相符
  [InlineData("SHA256:ohD8VZEXGWo6Ez8GSEJQ9WpafgLOtGGQCQo6Og")] // 帶前綴
  [InlineData("  ohD8VZEXGWo6Ez8GSEJQ9WpafgLOtGGQCQo6Og  ")] // 前後空白
  public void EvaluateHostKey_ReturnsMatch_WhenFingerprintEquals(string expected)
  {
    Assert.Equal(HostKeyDecision.Match, EvaluateHostKey(expected, Actual));
  }

  [Theory]
  [InlineData("OHD8VZEXGWO6EZ8GSEJQ9WPAFGLOTGGQCQO6OG")]   // 大小寫不同(base64 區分大小寫)
  [InlineData("differentfingerprintvalue")]                 // 內容不符
  public void EvaluateHostKey_ReturnsMismatch_WhenFingerprintDiffers(string expected)
  {
    Assert.Equal(HostKeyDecision.Mismatch, EvaluateHostKey(expected, Actual));
  }
}
