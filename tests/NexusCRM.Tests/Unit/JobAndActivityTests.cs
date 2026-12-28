using NexusCRM.Domain;
using Xunit;

namespace NexusCRM.Tests.Unit;

[Trait("Category", "Unit")]
public sealed class JobAndActivityTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly Guid ContactId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_job_starts_queued_and_due_when_created()
    {
        var job = JobRecord.Create(TenantId, JobType.WelcomeEmail, "{}", Now);

        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.True(job.IsRunnable(Now));
        Assert.Equal(0, job.Attempts);
    }

    [Fact]
    public void A_failed_job_waits_longer_each_time_and_gives_up_after_the_limit()
    {
        var job = JobRecord.Create(TenantId, JobType.WelcomeEmail, "{}", Now);

        Assert.True(job.MarkFailed("boom", Now, maxAttempts: 3));
        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal(1, job.Attempts);
        Assert.True(job.RunAfter > Now);
        Assert.False(job.IsRunnable(Now));

        Assert.True(job.MarkFailed("boom", Now, maxAttempts: 3));
        Assert.Equal(2, job.Attempts);

        Assert.False(job.MarkFailed("boom", Now, maxAttempts: 3));
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.NotNull(job.CompletedAt);
    }

    [Fact]
    public void A_successful_job_is_not_runnable_again()
    {
        var job = JobRecord.Create(TenantId, JobType.WelcomeEmail, "{}", Now);
        job.MarkSucceeded(Now);

        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.False(job.IsRunnable(Now));
    }

    [Fact]
    public void An_activity_without_a_deal_or_a_contact_is_refused() =>
        Assert.Throws<DomainValidationException>(
            () => Activity.Create(TenantId, OwnerId, ActivityType.Call, "Call back", Now));

    [Fact]
    public void Overdue_is_computed_from_the_clock()
    {
        var activity = Activity.Create(TenantId, OwnerId, ActivityType.Call, "Call back", Now, contactId: ContactId);

        Assert.False(activity.IsOverdue(Now.AddHours(-1)));
        Assert.True(activity.IsOverdue(Now.AddHours(1)));

        activity.Complete(Now.AddHours(2));

        Assert.False(activity.IsOverdue(Now.AddDays(1)));
        Assert.Equal(Now.AddHours(2), activity.CompletedAt);
    }

    [Fact]
    public void Completing_twice_keeps_the_first_timestamp()
    {
        var activity = Activity.Create(TenantId, OwnerId, ActivityType.Task, "Send quote", Now, contactId: ContactId);

        activity.Complete(Now);
        activity.Complete(Now.AddDays(1));

        Assert.Equal(Now, activity.CompletedAt);
    }

    [Fact]
    public void A_contact_normalises_its_own_fields()
    {
        var contact = Contact.Create(
            TenantId,
            OwnerId,
            "  Hassan   Ibrahim ",
            "  Hassan.Ibrahim@Example.COM ",
            "  +20 100 111 2233 ",
            " Cairo Metal Works ");

        Assert.Equal("Hassan Ibrahim", contact.FullName);
        Assert.Equal("hassan.ibrahim@example.com", contact.Email);
        Assert.Equal("+20 100 111 2233", contact.Phone);
        Assert.Equal("Cairo Metal Works", contact.Company);
        Assert.Equal(ContactStatus.Lead, contact.Status);
    }

    [Fact]
    public void An_idempotency_record_is_incomplete_until_the_response_is_stored()
    {
        var record = IdempotencyRecord.Begin(TenantId, "key-1", "hash", Now, TimeSpan.FromHours(24));

        Assert.False(record.IsComplete);
        Assert.True(record.Matches("hash"));
        Assert.False(record.Matches("other"));

        record.Complete(201, "{\"id\":\"x\"}", Now);

        Assert.True(record.IsComplete);
        Assert.Equal(201, record.StatusCode);
        Assert.False(record.IsExpired(Now));
        Assert.True(record.IsExpired(Now.AddDays(2)));
    }
}
