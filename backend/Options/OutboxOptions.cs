namespace BatamSg.Api.Options;

public sealed class OutboxOptions
{
    public int BatchSize { get; set; } = 10;
    public int PollIntervalSeconds { get; set; } = 5;
    public int MaxAttempts { get; set; } = 8;
    public int BaseDelaySeconds { get; set; } = 5;
    public int MaxDelaySeconds { get; set; } = 300;
    public int LockSeconds { get; set; } = 120;
}
