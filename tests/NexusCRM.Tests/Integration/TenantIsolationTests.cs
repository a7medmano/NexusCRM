using System.Net;
using System.Net.Http.Json;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using Xunit;

namespace NexusCRM.Tests.Integration;

/// <summary>
/// The test this project exists for: two workspaces on one database, and a second workspace that
/// tries every way it can think of to reach the first one's rows.
///
/// Every refusal is asserted, and the positive control (the owner still sees its own data) is
/// asserted too, so the suite cannot pass by breaking everything.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TenantIsolationTests(PostgresFixture fixture)
{
    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@isolation.test";

    [SkippableFact]
    public async Task A_workspace_can_never_read_or_write_another_workspaces_rows()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);

        var clientA = factory.CreateClient();
        var authA = await clientA.RegisterAsync("Alpha Works", UniqueEmail("alpha"));
        clientA.WithToken(authA.AccessToken);

        var contact = await clientA.CreateContactAsync("Hassan Ibrahim", UniqueEmail("hassan"));
        var deal = await clientA.CreateDealAsync(contact.Id, "Alpha fleet pilot", 185_000_00);

        Assert.Equal(1, (await clientA.GetContactsAsync()).TotalItems);
        Assert.Equal(1, (await clientA.GetDealsAsync()).TotalItems);

        var clientB = factory.CreateClient();
        var authB = await clientB.RegisterAsync("Beta Works", UniqueEmail("beta"));
        clientB.WithToken(authB.AccessToken);

        Assert.Equal(0, (await clientB.GetContactsAsync()).TotalItems);
        Assert.Equal(0, (await clientB.GetDealsAsync()).TotalItems);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/contacts/{contact.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/deals/{deal.Id}")).StatusCode);

        var patch = await clientB.PatchJsonAsync($"/api/v1/contacts/{contact.Id}", new
        {
            fullName = "Hijacked",
            email = "hijacked@example.com",
        });
        Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.DeleteAsync($"/api/v1/contacts/{contact.Id}")).StatusCode);

        var foreignDeal = await clientB.PostJsonAsync(
            "/api/v1/deals",
            new { title = "Injected", contactId = contact.Id, amountMinor = 1000, currency = "EGP" },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, foreignDeal.StatusCode);

        var foreignActivity = await clientB.PostJsonAsync(
            "/api/v1/activities",
            new { type = "Call", subject = "Injected", dueAt = DateTimeOffset.UtcNow, dealId = deal.Id },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, foreignActivity.StatusCode);

        var reportB = await clientB.GetReportAsync(refresh: true);
        Assert.Equal(0, reportB.OpenDealCount);
        Assert.Equal(0, reportB.WonDealCount);
        Assert.Empty(reportB.Totals);

        var auditB = await clientB.GetFromJsonAsync<PageResponse<AuditEventResponse>>("/api/v1/audit", ApiClient.Json);
        Assert.NotNull(auditB);
        Assert.DoesNotContain(auditB!.Items, entry => entry.Action == "contact.created");

        var jobsB = await clientB.GetJobsAsync();
        Assert.DoesNotContain(jobsB.Recent, job => job.Type == JobType.DealStageChanged);
    }

    [SkippableFact]
    public async Task The_tenant_cannot_be_chosen_by_the_client()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);

        var clientA = factory.CreateClient();
        var authA = await clientA.RegisterAsync("Gamma Works", UniqueEmail("gamma"));
        clientA.WithToken(authA.AccessToken);
        await clientA.CreateContactAsync("Gamma Contact", UniqueEmail("gamma-contact"));

        var clientB = factory.CreateClient();
        var authB = await clientB.RegisterAsync("Delta Works", UniqueEmail("delta"));
        clientB.WithToken(authB.AccessToken);

        // A header and a query string that both name workspace A. Neither is read: the tenant
        // comes from the signed token and nowhere else.
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/contacts?tenantId={authA.User.TenantId}");
        request.Headers.Add("X-Tenant-Id", authA.User.TenantId.ToString());

        var response = await clientB.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var page = await response.Content.ReadFromJsonAsync<PageResponse<ContactResponse>>(ApiClient.Json);
        Assert.Equal(0, page!.TotalItems);
        Assert.NotEqual(authA.User.TenantId, authB.User.TenantId);
    }
}
