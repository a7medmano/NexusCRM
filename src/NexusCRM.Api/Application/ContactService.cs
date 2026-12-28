using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// Contacts. Every query in this class is written without a tenant predicate on purpose: the
/// global filter on the context supplies it, which is the whole point of the design. A contact
/// that belongs to another workspace is not "found and then refused" - it is never returned, so
/// the API answers 404 exactly as it would for an id that does not exist.
/// </summary>
public sealed class ContactService(AppDbContext dbContext)
{
    public async Task<PageResponse<ContactResponse>> ListAsync(
        string? search,
        ContactStatus? status,
        Guid? ownerUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var (normalisedPage, normalisedSize) = Paging.Normalise(page, pageSize);

        var query = dbContext.Contacts.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(contact =>
                EF.Functions.ILike(contact.FullName, pattern)
                || EF.Functions.ILike(contact.Email, pattern)
                || (contact.Company != null && EF.Functions.ILike(contact.Company, pattern)));
        }

        if (status is not null)
        {
            query = query.Where(contact => contact.Status == status);
        }

        if (ownerUserId is not null)
        {
            query = query.Where(contact => contact.OwnerUserId == ownerUserId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(contact => contact.CreatedAt)
            .Skip((normalisedPage - 1) * normalisedSize)
            .Take(normalisedSize)
            .ToListAsync(cancellationToken);

        return Paging.ToResponse(items.Select(Map).ToList(), normalisedPage, normalisedSize, total);
    }

    public async Task<ContactResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Map(await FindAsync(id, cancellationToken));

    public async Task<ContactResponse> CreateAsync(
        CreateContactRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        var ownerId = request.OwnerUserId ?? callerId;
        await EnsureActiveOwnerAsync(ownerId, cancellationToken);

        var contact = Contact.Create(
            dbContext.CurrentTenantId,
            ownerId,
            request.FullName,
            request.Email,
            request.Phone,
            request.Company,
            request.JobTitle,
            request.Notes);

        dbContext.Contacts.Add(contact);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "contact.created",
            "contact",
            contact.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(contact);
    }

    public async Task<ContactResponse> UpdateAsync(
        Guid id,
        UpdateContactRequest request,
        Guid callerId,
        CancellationToken cancellationToken)
    {
        var contact = await FindAsync(id, cancellationToken);

        contact.Update(
            request.FullName,
            request.Email,
            request.Phone,
            request.Company,
            request.JobTitle,
            request.Notes);

        if (request.Status is not null)
        {
            contact.ChangeStatus(request.Status.Value);
        }

        if (request.OwnerUserId is not null)
        {
            await EnsureActiveOwnerAsync(request.OwnerUserId.Value, cancellationToken);
            contact.ChangeOwner(request.OwnerUserId.Value);
        }

        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "contact.updated",
            "contact",
            contact.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(contact);
    }

    public async Task DeleteAsync(Guid id, Guid callerId, CancellationToken cancellationToken)
    {
        var contact = await FindAsync(id, cancellationToken);

        dbContext.Contacts.Remove(contact);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            callerId,
            "contact.deleted",
            "contact",
            contact.Id));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<Contact> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await dbContext.Contacts.SingleOrDefaultAsync(contact => contact.Id == id, cancellationToken)
        ?? throw new DomainNotFoundException(
            DomainErrorCodes.NotFound,
            "No such contact in this workspace.");

    /// <summary>An owner has to be a real, active user of this workspace - the filter makes "of this workspace" free.</summary>
    private async Task EnsureActiveOwnerAsync(Guid userId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.Users.AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);
        if (!exists)
        {
            throw new DomainValidationException(
                DomainErrorCodes.ValidationFailed,
                "The owner must be an active user of this workspace.");
        }
    }

    private static ContactResponse Map(Contact contact) => new(
        contact.Id,
        contact.FullName,
        contact.Email,
        contact.Phone,
        contact.Company,
        contact.JobTitle,
        contact.Status,
        contact.OwnerUserId,
        contact.Notes,
        contact.CreatedAt,
        contact.UpdatedAt);
}
