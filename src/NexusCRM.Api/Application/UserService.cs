using NexusCRM.Api.Common;
using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Persistence;
using NexusCRM.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// Managing the people in a workspace. Two rules live here rather than in an endpoint:
/// only an owner can create or demote another owner, and the workspace can never end up with
/// zero active owners.
/// </summary>
public sealed class UserService(AppDbContext dbContext, IPasswordHasher passwordHasher)
{
    public async Task<PageResponse<UserResponse>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        var (normalisedPage, normalisedSize) = Paging.Normalise(page, pageSize);

        var query = dbContext.Users.AsNoTracking().OrderBy(user => user.CreatedAt);
        var total = await query.CountAsync(cancellationToken);

        var users = await query
            .Skip((normalisedPage - 1) * normalisedSize)
            .Take(normalisedSize)
            .ToListAsync(cancellationToken);

        return Paging.ToResponse(users.Select(Map).ToList(), normalisedPage, normalisedSize, total);
    }

    public async Task<UserResponse> CreateAsync(
        CreateUserRequest request,
        UserRole callerRole,
        CancellationToken cancellationToken)
    {
        var email = EmailAddress.Normalise(request.Email);

        if (request.Role == UserRole.Owner && callerRole != UserRole.Owner)
        {
            throw new DomainForbiddenException(
                DomainErrorCodes.Forbidden,
                "Only an owner can add another owner.");
        }

        var taken = await dbContext.Users
            .IgnoreQueryFilters()
            .AnyAsync(user => user.Email == email, cancellationToken);

        if (taken)
        {
            throw new DomainConflictException(
                DomainErrorCodes.DuplicateEmail,
                "That email already has an account.");
        }

        var user = User.Create(
            dbContext.CurrentTenantId,
            email,
            passwordHasher.Hash(request.Password),
            request.FullName,
            request.Role);

        dbContext.Users.Add(user);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            null,
            "user.created",
            "user",
            user.Id,
            "{\"role\":\"" + user.Role + "\"}"));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(user);
    }

    public async Task<UserResponse> UpdateAsync(
        Guid userId,
        UpdateUserRequest request,
        UserRole callerRole,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .SingleOrDefaultAsync(row => row.Id == userId, cancellationToken)
            ?? throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such user in this workspace.");

        var roleChanging = request.Role is not null && request.Role != user.Role;
        var deactivating = request.IsActive is false && user.IsActive;

        if ((roleChanging || deactivating) && user.Role == UserRole.Owner)
        {
            if (callerRole != UserRole.Owner)
            {
                throw new DomainForbiddenException(
                    DomainErrorCodes.Forbidden,
                    "Only an owner can change another owner.");
            }

            if (deactivating || request.Role != UserRole.Owner)
            {
                var activeOwners = await dbContext.Users
                    .CountAsync(row => row.Role == UserRole.Owner && row.IsActive, cancellationToken);

                if (activeOwners <= 1)
                {
                    throw new DomainConflictException(
                        DomainErrorCodes.LastOwner,
                        "This is the last active owner. Promote someone else to owner first.");
                }
            }
        }

        if (request.Role is not null && request.Role == UserRole.Owner && callerRole != UserRole.Owner)
        {
            throw new DomainForbiddenException(
                DomainErrorCodes.Forbidden,
                "Only an owner can promote someone to owner.");
        }

        if (request.Role is not null)
        {
            user.ChangeRole(request.Role.Value);
        }

        if (request.IsActive is true)
        {
            user.Activate();
        }
        else if (deactivating)
        {
            user.Deactivate();
        }

        dbContext.AuditEvents.Add(AuditEvent.Record(
            dbContext.CurrentTenantId,
            actorId,
            "user.updated",
            "user",
            user.Id,
            "{\"role\":\"" + user.Role + "\",\"isActive\":" + (user.IsActive ? "true" : "false") + "}"));

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(user);
    }

    private static UserResponse Map(User user) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.Role,
        user.IsActive,
        user.LastLoginAt,
        user.CreatedAt);
}
