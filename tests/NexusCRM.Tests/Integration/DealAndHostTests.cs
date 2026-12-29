using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Jobs;
using NexusCRM.Infrastructure.Tenancy;
using Xunit;

namespace NexusCRM.Tests.Integration;

/// <summary>
/// The lifecycle of a deal and the background job it queues, driven end to end: the API writes
/// the row, the queue carries the id, and the production processor runs it.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DealAndJobTests(PostgresFixture fixture)
{
    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@deals.test";

    [SkippableFact]
    public async Task Winning_a_deal_closes_it_and_queues_a_job_that_the_processor_completes()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Pipeline Ltd", UniqueEmail("pipeline"));
        client.WithToken(auth.AccessToken);

        var contact = await client.CreateContactAsync("Karim Mostafa", UniqueEmail("karim"));
        var deal = await client.CreateDealAsync(contact.Id, "Packaging renewal", 3_100_000);

        var won = await client.PostJsonAsync($"/api/v1/deals/{deal.Id}/stage", new { stage = "Won" }, Guid.NewGuid().ToString());
        won.EnsureSuccessStatusCode();

        var afterWin = await won.Content.ReadFromJsonAsync<DealResponse>(ApiClient.Json);
        Assert.Equal(DealStage.Won, afterWin!.Stage);
        Assert.False(afterWin.IsOpen);
        Assert.NotNull(afterWin.ClosedAt);

        var edit = await client.PatchJsonAsync($"/api/v1/deals/{deal.Id}", new { title = "Changed", amountMinor = 1, currency = "EGP" });
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal("deal-closed", await edit.ProblemCodeAsync());

        var moveAgain = await client.PostJsonAsync($"/api/v1/deals/{deal.Id}/stage", new { stage = "Proposal" }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Conflict, moveAgain.StatusCode);

        var jobs = await client.GetJobsAsync();
        var job = Assert.Single(jobs.Recent, row => row.Type == JobType.DealStageChanged);
        Assert.Equal(JobStatus.Queued, job.Status);

        using (var scope = factory.Services.CreateScope())
        {
            var tenantContext = scope.ServiceProvider.GetRequiredService<TenantContext>();
            tenantContext.SetTenant(auth.User.TenantId);

            var processor = scope.ServiceProvider.GetRequiredService<JobProcessor>();
            Assert.True(await processor.ProcessAsync(job.Id));
        }

        var afterRun = await client.GetJobsAsync();
        var completed = Assert.Single(afterRun.Recent, row => row.Id == job.Id);
        Assert.Equal(JobStatus.Succeeded, completed.Status);
        Assert.Equal(1, afterRun.Succeeded);
    }

    [SkippableFact]
    public async Task Completing_an_activity_twice_is_not_an_error()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Activity Ltd", UniqueEmail("activity"));
        client.WithToken(auth.AccessToken);

        var contact = await client.CreateContactAsync("Dina Fahmy", UniqueEmail("dina"));

        var created = await client.PostJsonAsync("/api/v1/activities", new
        {
            type = "Call",
            subject = "Follow up",
            dueAt = DateTimeOffset.UtcNow.AddHours(-2),
            contactId = contact.Id,
        }, Guid.NewGuid().ToString());
        created.EnsureSuccessStatusCode();
        var activity = await created.Content.ReadFromJsonAsync<ActivityResponse>(ApiClient.Json);

        var first = await client.PostAsync($"/api/v1/activities/{activity!.Id}/complete", null);
        var second = await client.PostAsync($"/api/v1/activities/{activity.Id}/complete", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var overdue = await client.GetFromJsonAsync<PageResponse<ActivityResponse>>("/api/v1/activities?overdueOnly=true", ApiClient.Json);
        Assert.Equal(0, overdue!.TotalItems);
    }
}

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ReportAndHostTests(PostgresFixture fixture)
{
    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@report.test";

    [SkippableFact]
    public async Task The_report_is_cached_per_workspace_and_invalidated_by_a_write()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Report Ltd", UniqueEmail("report"));
        client.WithToken(auth.AccessToken);

        var contact = await client.CreateContactAsync("Report Contact", UniqueEmail("report-contact"));
        await client.CreateDealAsync(contact.Id, "Report deal", 100_000);

        var first = await client.GetReportAsync();
        Assert.False(first.ServedFromCache);

        var second = await client.GetReportAsync();
        Assert.True(second.ServedFromCache);
        Assert.Equal(first.OpenDealCount, second.OpenDealCount);

        await client.CreateDealAsync(contact.Id, "Second deal", 50_000);

        var third = await client.GetReportAsync();
        Assert.False(third.ServedFromCache);
        Assert.Equal(2, third.OpenDealCount);
        Assert.Equal(150_000, third.Totals.Single(total => total.Currency == "EGP").OpenAmountMinor);
    }

    [SkippableFact]
    public async Task The_host_root_serves_the_landing_page_and_health_reports_the_database()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();

        var landing = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
        Assert.Equal("text/html", landing.Content.Headers.ContentType?.MediaType);
        Assert.Contains("NexusCRM", await landing.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        var meta = await client.GetFromJsonAsync<Dictionary<string, object>>("/api/v1/meta");
        Assert.NotNull(meta);
        Assert.True(meta!.ContainsKey("roles"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);
    }
}
