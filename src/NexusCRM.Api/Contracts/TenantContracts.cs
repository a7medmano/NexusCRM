using System.ComponentModel.DataAnnotations;
using NexusCRM.Domain;

namespace NexusCRM.Api.Contracts;

public sealed record TenantResponse(
    Guid Id,
    string Name,
    string Slug,
    TenantPlan Plan,
    int MemberCount,
    DateTimeOffset CreatedAt);

public sealed record UpdateTenantRequest
{
    [StringLength(Tenant.NameMaxLength, MinimumLength = 2)]
    public string? Name { get; init; }

    public TenantPlan? Plan { get; init; }
}
