using TEJimporter.Biz;
using TickerQ.Utilities.Base;

namespace TEJimporter;

public class DataFeedJob(ILogger<DataFeedJob> logger, DataFeedBroker broker)
{
  [TickerFunction("data-feed", cronExpression: "%CronTicker:DataFeed%")]
  public async Task DataFeedProcess(
    TickerFunctionContext context,
    CancellationToken cancellationToken)
  {
    var localScheduledFor = TimeZoneInfo.ConvertTimeFromUtc(
      DateTime.SpecifyKind(context.ScheduledFor, DateTimeKind.Utc),
      TimeZoneInfo.Local);

    logger.LogInformation("Job {functionName} started. Scheduled: {scheduledFor:yyyy-MM-dd HH:mm:ss}", context.FunctionName, localScheduledFor);

    var result = await broker.RunAsync(cancellationToken);

    logger.LogInformation("Job {functionName} completed. SFTP 傳檔結果:成功 {Success} 筆,失敗 {Failure} 筆。",
      context.FunctionName, result.SuccessCount, result.FailureCount);
  }
}
