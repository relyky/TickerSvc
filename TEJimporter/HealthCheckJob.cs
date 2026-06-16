using TickerQ.Utilities.Base;

namespace TEJimporter;

public class HealthCheckJob(ILogger<HealthCheckJob> logger)
{
  [TickerFunction("health-check", cronExpression: "%CronTicker:HealthCheck%")]
  public async Task HealthCheck(
    TickerFunctionContext context,
    CancellationToken cancellationToken)
  {
    var localScheduledFor = TimeZoneInfo.ConvertTimeFromUtc(
      DateTime.SpecifyKind(context.ScheduledFor, DateTimeKind.Utc),
      TimeZoneInfo.Local);

    logger.LogInformation("Job {functionName} executed. Scheduled: {scheduledFor:yyyy-MM-dd HH:mm:ss}", context.FunctionName, localScheduledFor);
  }
}
