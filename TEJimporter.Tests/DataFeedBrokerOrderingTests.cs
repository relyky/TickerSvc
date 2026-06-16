using TEJimporter.Biz;

namespace TEJimporter.Tests;

/// <summary>
/// DataFeedBroker 的「_del 主檔名優先」純函式排序測試。不需 SFTP server。
/// </summary>
public class DataFeedBrokerOrderingTests
{
  [Fact]
  public void OrderByDelPriority_PutsDelFilesBeforeOthers()
  {
    string[] input = ["a.txt", "b_del.csv"];

    var result = DataFeedBroker.OrderByDelPriority(input, n => n);

    Assert.Equal(["b_del.csv", "a.txt"], result);
  }

  [Fact]
  public void OrderByDelPriority_KeepsOriginalOrderWithinEachGroup()
  {
    string[] input = ["a.txt", "b.txt", "c_del.x", "d_del.y"];

    var result = DataFeedBroker.OrderByDelPriority(input, n => n);

    // _del 整組在前並維持原序(c_del, d_del),非 _del 組亦維持原序(a, b)
    Assert.Equal(["c_del.x", "d_del.y", "a.txt", "b.txt"], result);
  }

  [Theory]
  [InlineData("report_del.csv", true)]   // 主檔名 report_del → 符合
  [InlineData("data_del", true)]         // 無副檔名,主檔名 data_del → 符合
  [InlineData("report.csv", false)]      // 主檔名 report → 不符
  [InlineData("data.del", false)]        // 副檔名為 .del,主檔名 data → 不符
  [InlineData("REPORT_DEL.csv", false)]  // 大寫 _DEL → 區分大小寫,不符
  [InlineData("x_del.tar.gz", false)]    // 多重副檔名,主檔名 x_del.tar → 不符
  public void IsDelPriority_MatchesOnlyMainNameEndingWithLowercaseDel(string fileName, bool expected)
  {
    Assert.Equal(expected, DataFeedBroker.IsDelPriority(fileName));
  }
}
