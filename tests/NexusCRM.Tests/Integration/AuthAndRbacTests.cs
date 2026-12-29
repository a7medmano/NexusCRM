using System.Net;
using System.Net.Http.Json;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using Xunit;

namespace NexusCRM.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuthIntegrationTests(PostgresFixture fixture)
{
    private static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@auth.test";

    [SkippableFact]
    public async Task Register_creates_a_workspace_and_an_owner_who_can_read_their_profile()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!);
        var client = factory.CreateClient();

        var auth = await client.RegisterAsync("Nile Logistics", UniqueEmail("owner"));
        Assert.Equal(UserRole.Owner, auth.User.Role);
        Assert.Contains("TenantManage", auth.User.Permissions);
        Assert.Equal("Nile Logistics", auth.User.TenantName);
        Assert.StartsWith("nile-logistics", auth.User.TenantSlug, StringComparison.Ordinal);

        client.WithToken(auth.AccessToken);
        var me = await client.GetFromJsonAsync<UserProfileResponse>("/api/v1/auth/me", ApiClient.Json);

        Assert.NotNull(me);
        Assert.Equal(auth.User.Id, me!.Id);
        Assert.Equal(auth.User.TenantId, me.TenantId);
    }

    [SkippableFact]
    public async Task A_wrong_password_is_401_with_a_stable_code()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!);
        var client = factory.CreateClient();
        var email = UniqueEmail("wrongpass");
        await client.RegisterAsync("Wrong Pass Ltd", email);

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "not-the-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await response.ProblemCodeAsync());
    }

    [SkippableFact]
    public async Task A_refresh_token_rotates_and_the_old_one_stops_working()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!);
        var client = factory.CreateClient();
        var email = UniqueEmail("rotate");
        var auth = await client.RegisterAsync("Rotate Ltd", email);

        var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        refreshed.EnsureSuccessStatusCode();
        var second = await refreshed.Content.ReadFromJsonAsync<AuthResponse>(ApiClient.Json);

        Assert.NotNull(second);
        Assert.NotEqual(auth.RefreshToken, second!.RefreshToken);

        var replay = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [SkippableFact]
    public async Task An_email_can_only_belong_to_one_account_across_the_whole_platform()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!);
        var client = factory.CreateClient();
        var email = UniqueEmail("duplicate");

        await client.RegisterAsync("First Ltd", email);

        var second = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            tenantName = "Second Ltd",
            email,
            password = "Sup3rSecret!42",
            fullName = "Second Owner",
        });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("duplicate-email", await second.ProblemCodeAsync());
    }

    [SkippableFact]
    public async Task A_request_without_a_token_is_401_problem_details()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");

        using var factory = new ApiFactory(fixture.ConnectionString!);
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/contacts");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("unauthorized", await response.ProblemCodeAsync());
    }
}

/// <summary>
/// The refusal side of the role model, over HTTP. Each test signs in as a seeded account with a
/// known role and asserts the 403 that role must get - not only the 200 it may get.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RbacIntegrationTests(PostgresFixture fixture)
{
    private static async Task<HttpClient> SignInAsync(ApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var auth = await client.LoginAsync(email, ApiFactory.DemoPassword);
        client.WithToken(auth.AccessToken);
        return client;
    }

    [SkippableFact]
    public async Task A_viewer_reads_but_cannot_write_anything()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");
        using var factory = new ApiFactory(fixture.ConnectionString!);
        var viewer = await SignInAsync(factory, "viewer@acme.test");

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/v1/contacts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/v1/deals")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/v1/reports/pipeline")).StatusCode);

        var write = await viewer.PostJsonAsync(
            "/api/v1/contacts",
            new { fullName = "Blocked", email = "blocked@example.com" },
            Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal("forbidden", await write.ProblemCodeAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PatchJsonAsync("/api/v1/tenant", new { name = "Renamed" })).StatusCode);
    }

    [SkippableFact]
    public async Task A_sales_rep_sells_but_cannot_manage_people_the_tenant_or_the_audit_trail()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");
        using var factory = new ApiFactory(fixture.ConnectionString!);
        var rep = await SignInAsync(factory, "rep@acme.test");

        var created = await rep.CreateContactAsync("Rep Contact", $"rep.{Guid.NewGuid():N}@acme.test");
        Assert.NotEqual(Guid.Empty, created.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await rep.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rep.GetAsync("/api/v1/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rep.GetAsync("/api/v1/jobs")).StatusCode);

        var addUser = await rep.PostJsonAsync(
            "/api/v1/users",
            new { email = $"new.{Guid.NewGuid():N}@acme.test", password = "Sup3rSecret!42", fullName = "New Person", role = "Viewer" },
            Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Forbidden, addUser.StatusCode);
    }

    [SkippableFact]
    public async Task An_admin_manages_people_but_not_the_workspace_itself()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");
        using var factory = new ApiFactory(fixture.ConnectionString!);
        var admin = await SignInAsync(factory, "admin@acme.test");

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/users")).StatusCode);

        var addViewer = await admin.PostJsonAsync(
            "/api/v1/users",
            new { email = $"viewer2.{Guid.NewGuid():N}@acme.test", password = "Sup3rSecret!42", fullName = "Second Viewer", role = "Viewer" },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, addViewer.StatusCode);

        var addOwner = await admin.PostJsonAsync(
            "/api/v1/users",
            new { email = $"owner2.{Guid.NewGuid():N}@acme.test", password = "Sup3rSecret!42", fullName = "Second Owner", role = "Owner" },
            Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Forbidden, addOwner.StatusCode);

        var rename = await admin.PatchJsonAsync("/api/v1/tenant", new { name = "Acme Renamed" });
        Assert.Equal(HttpStatusCode.Forbidden, rename.StatusCode);
    }

    [SkippableFact]
    public async Task An_owner_manages_the_workspace_but_cannot_leave_it_without_one()
    {
        Skip.IfNot(fixture.IsAvailable, "TEST_DATABASE_CONNECTION is not set");
        using var factory = new ApiFactory(fixture.ConnectionString!);
        var owner = await SignInAsync(factory, "owner@acme.test");

        var rename = await owner.PatchJsonAsync("/api/v1/tenant", new { name = "Acme Robotics Egypt" });
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);

        var me = await owner.GetFromJsonAsync<UserProfileResponse>("/api/v1/auth/me", ApiClient.Json);

        var demoteSelf = await owner.PatchJsonAsync($"/api/v1/users/{me!.Id}", new { role = "Viewer" });
        Assert.Equal(HttpStatusCode.Conflict, demoteSelf.StatusCode);
        Assert.Equal("last-owner", await demoteSelf.ProblemCodeAsync());
    }
}
