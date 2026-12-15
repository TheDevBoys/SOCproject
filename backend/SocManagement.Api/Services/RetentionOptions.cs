namespace SocManagement.Api.Services;

public class RetentionOptions
{
    public const string SectionName = "Retention";

    public bool AutomaticCleanupEnabled { get; set; }

    public int IntervalMinutes { get; set; } = 60;

    public int BatchSize { get; set; } = 200;

    public int MaxBatchesPerRun { get; set; } = 50;

    public int NormalizedIntervalMinutes => Math.Clamp(IntervalMinutes, 5, 24 * 60);

    public int NormalizedBatchSize => Math.Clamp(BatchSize, 1, 1000);

    public int NormalizedMaxBatches => Math.Clamp(MaxBatchesPerRun, 1, 1000);
}
