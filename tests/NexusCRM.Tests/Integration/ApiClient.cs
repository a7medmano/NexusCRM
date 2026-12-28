using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NexusCRM.Api.Contracts;

namespace NexusCRM.Tests.Integration;

/// <summary>Small helpers so a test reads as a scenario rather than as HTTP plumbing.</summary>
internal static class ApiClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<AuthResponse> RegisterAsync(
        this HttpClient client,
        string tenantName,
        string email,
        string password = "Sup3rSecret!42",
        string fullName = "Test Owner")
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            tenantName,
            email,
            password,
            fullName,
        });

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
    }

    public static async Task<AuthResponse> LoginAsync(this HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
    }

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static Task<HttpResponseMessage> PostJsonAsync(
        this HttpClient client,
        string path,
        object body,
        string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json"),
        };

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> PatchJsonAsync(this HttpClient client, string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json"),
        };

        return client.SendAsync(request);
    }

    public static async Task<ContactResponse> CreateContactAsync(
        this HttpClient client,
        string fullName,
        string email,
        string? idempotencyKey = null)
    {
        var response = await client.PostJsonAsync(
            "/api/v1/contacts",
            new { fullName, email, company = "Test Co" },
            idempotencyKey ?? Guid.NewGuid().ToString());

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ContactResponse>(Json))!;
    }

    public static async Task<DealResponse> CreateDealAsync(
        this HttpClient client,
        Guid contactId,
        string title = "Pilot deal",
        long amountMinor = 250_000,
        string currency = "EGP",
        string? idempotencyKey = null)
    {
        var response = await client.PostJsonAsync(
            "/api/v1/deals",
            new { title, contactId, amountMinor, currency },
            idempotencyKey ?? Guid.NewGuid().ToString());

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DealResponse>(Json))!;
    }

    public static async Task<PageResponse<ContactResponse>> GetContactsAsync(this HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/contacts");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PageResponse<ContactResponse>>(Json))!;
    }

    public static async Task<PageResponse<DealResponse>> GetDealsAsync(this HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/deals");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PageResponse<DealResponse>>(Json))!;
    }

    public static async Task<PipelineReportResponse> GetReportAsync(this HttpClient client, bool refresh = false)
    {
        var response = await client.GetAsync($"/api/v1/reports/pipeline?refresh={refresh.ToString().ToLowerInvariant()}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PipelineReportResponse>(Json))!;
    }

    public static async Task<JobSummaryResponse> GetJobsAsync(this HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/jobs");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JobSummaryResponse>(Json))!;
    }

    /// <summary>Reads the stable code extension out of a problem-details body.</summary>
    public static async Task<string?> ProblemCodeAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
