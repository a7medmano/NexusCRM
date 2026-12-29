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
/// The writes that must not happen twice. The replay is the interesting assertion: the second
/// request gets the first answer, byte for byte, and the database still holds one row.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class IdempotencyTests(PostgresFixture fixture)
{
    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@idempotency.test";

    [SkippableFact]
    public async Task A_retried_create_returns_the_first_answer_and_creates_one_contact()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Idempotent Ltd", UniqueEmail("idem"));
        client.WithToken(auth.AccessToken);

        var key = Guid.NewGuid().ToString();
        var body = new { fullName = "Nour El Sayed", email = UniqueEmail("nour"), company = "Nile Logistics" };

        var first = await client.PostJsonAsync("/api/v1/contacts", body, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<ContactResponse>(ApiClient.Json);

        var second = await client.PostJsonAsync("/api/v1/contacts", body, key);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replay").Single());
        var replayed = await second.Content.ReadFromJsonAsync<ContactResponse>(ApiClient.Json);

        Assert.Equal(created!.Id, replayed!.Id);
        Assert.Equal(1, (await client.GetContactsAsync()).TotalItems);
    }

    [SkippableFact]
    public async Task The_same_key_with_a_different_body_is_a_409()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Key Reuse Ltd", UniqueEmail("reuse"));
        client.WithToken(auth.AccessToken);

        var key = Guid.NewGuid().ToString();
        await client.PostJsonAsync("/api/v1/contacts", new { fullName = "First Body", email = UniqueEmail("first") }, key);

        var conflict = await client.PostJsonAsync("/api/v1/contacts", new { fullName = "Second Body", email = UniqueEmail("second") }, key);

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("idempotency-key-reuse", await conflict.ProblemCodeAsync());
    }

    [SkippableFact]
    public async Task A_critical_write_without_a_key_is_refused()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("No Key Ltd", UniqueEmail("nokey"));
        client.WithToken(auth.AccessToken);

        var response = await client.PostJsonAsync("/api/v1/contacts", new { fullName = "No Key", email = UniqueEmail("nokey-contact") });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("idempotency-key-required", await response.ProblemCodeAsync());
    }

    [SkippableFact]
    public async Task A_replayed_stage_change_does_not_move_the_deal_twice()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!, seed: false);
        var client = factory.CreateClient();
        var auth = await client.RegisterAsync("Stage Replay Ltd", UniqueEmail("stage"));
        client.WithToken(auth.AccessToken);

        var contact = await client.CreateContactAsync("Stage Contact", UniqueEmail("stage-contact"));
        var deal = await client.CreateDealAsync(contact.Id, "Replay deal", 500_000);

        var key = Guid.NewGuid().ToString();
        var first = await client.PostJsonAsync($"/api/v1/deals/{deal.Id}/stage", new { stage = "Won" }, key);
        first.EnsureSuccessStatusCode();

        var second = await client.PostJsonAsync($"/api/v1/deals/{deal.Id}/stage", new { stage = "Won" }, key);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replay").Single());

        var stored = await client.GetFromJsonAsync<DealResponse>($"/api/v1/deals/{deal.Id}", ApiClient.Json);
        Assert.Equal(DealStage.Won, stored!.Stage);
    }
}
