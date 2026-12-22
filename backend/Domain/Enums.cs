namespace BatamSg.Api.Domain;

public enum BatchStatus
{
    Created,
    QCPassed,
    ExportCleared,
    Delivered
}

public enum AnchorStatus
{
    PENDING_ANCHOR,
    CONFIRMED,
    FAILED
}

public enum OutboxStatus
{
    PENDING,
    PROCESSING,
    CONFIRMED,
    FAILED
}
