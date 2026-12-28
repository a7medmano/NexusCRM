namespace NexusCRM.Infrastructure.Jobs;

/// <summary>
/// What travels through the queue: which tenant the work belongs to, and which row describes it.
/// The tenant travels with the message so the worker can set the tenant context before it reads
/// anything - the queue is not a place to look up data.
/// </summary>
public readonly record struct JobMessage(Guid TenantId, Guid JobId)
{
    public override string ToString() => TenantId.ToString("N") + "|" + JobId.ToString("N");

    public static bool TryParse(string? value, out JobMessage message)
    {
        message = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('|');
        if (parts.Length != 2
            || !Guid.TryParse(parts[0], out var tenantId)
            || !Guid.TryParse(parts[1], out var jobId))
        {
            return false;
        }

        message = new JobMessage(tenantId, jobId);
        return true;
    }
}
