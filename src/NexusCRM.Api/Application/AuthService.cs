using NexusCRM.Api.Contracts;
using NexusCRM.Domain;
using NexusCRM.Infrastructure.Jobs;
using NexusCRM.Infrastructure.Persistence;
using NexusCRM.Infrastructure.Security;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace NexusCRM.Api.Application;

/// <summary>
/// Sign-up, sign-in, refresh and sign-out.
///
/// Two lookups here are deliberately global (IgnoreQueryFilters), and both are marked:
/// sign-up has to know whether an email is taken anywhere, and sign-in has to find the account
/// before it knows the tenant. Neither returns tenant data - one returns a boolean, the other a
/// password hash that is only used for a comparison.
/// </summary>
public sealed class AuthService(
    AppDbContext dbContext,
    IPasswordHasher passwordHasher,
    TokenService tokenService,
    TenantContext tenantContext,
    JobDispatcher jobs,
    TimeProvider timeProvider,
    ILogger<AuthService> logger)
{
    /// <summary>A real hash to compare against when no account exists, so a wrong email and a
    /// wrong password take the same time.</summary>
    private static readonly Lazy<string> DummyHash =
        new(() => new AspNetPasswordHasher().Hash(Guid.NewGuid().ToString()));

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Normalise(request.Email);

        var emailTaken = await dbContext.Users
            .IgnoreQueryFilters()
            .AnyAsync(user => user.Email == email, cancellationToken);

        if (emailTaken)
        {
            throw new DomainConflictException(
                DomainErrorCodes.DuplicateEmail,
                "That email already has an account. Sign in instead.");
        }

        var tenant = await CreateTenantAsync(request.TenantName, request.TenantSlug, cancellationToken);
        tenantContext.SetTenant(tenant.Id);

        var owner = User.Create(
            tenant.Id,
            email,
            passwordHasher.Hash(request.Password),
            request.FullName,
            UserRole.Owner);

        dbContext.Users.Add(owner);
        dbContext.AuditEvents.Add(AuditEvent.Record(
            tenant.Id,
            owner.Id,
            "tenant.created",
            "tenant",
            tenant.Id,
            $"{{\"slug\":\"{tenant.Slug}\"}}"));

        await dbContext.SaveChangesAsync(cancellationToken);

        await jobs.EnqueueAsync(
            tenant.Id,
            JobType.WelcomeEmail,
            $"{{\"userId\":\"{owner.Id}\",\"email\":\"{owner.Email}\"}}",
            deduplicationKey: $"welcome:{owner.Id}",
            cancellationToken);

        logger.LogInformation("Created tenant {Slug} with owner {Email}.", tenant.Slug, owner.Email);
        return await IssueTokensAsync(owner, tenant, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Normalise(request.Email);

        // Global by necessity: the account is found before the tenant is known.
        var user = await dbContext.Users
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);

        if (user is null)
        {
            passwordHasher.Verify(DummyHash.Value, request.Password);
            throw new DomainUnauthorizedException(
                DomainErrorCodes.InvalidCredentials,
                "That email and password combination is not right.");
        }

        if (!passwordHasher.Verify(user.PasswordHash, request.Password))
        {
            throw new DomainUnauthorizedException(
                DomainErrorCodes.InvalidCredentials,
                "That email and password combination is not right.");
        }

        if (!user.IsActive)
        {
            throw new DomainForbiddenException(
                DomainErrorCodes.AccountDisabled,
                "This account has been deactivated by a workspace administrator.");
        }

        tenantContext.SetTenant(user.TenantId);
        user.RecordLogin(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);

        var tenant = await dbContext.Tenants.SingleAsync(row => row.Id == user.TenantId, cancellationToken);
        return await IssueTokensAsync(user, tenant, cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = tokenService.HashRefreshToken(request.RefreshToken);

        // Global by necessity: the token is what identifies the tenant.
        var stored = await dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            throw new DomainUnauthorizedException(
                DomainErrorCodes.InvalidCredentials,
                "That refresh token is not valid.");
        }

        tenantContext.SetTenant(stored.TenantId);

        if (!stored.IsActive(timeProvider.GetUtcNow()))
        {
            throw new DomainUnauthorizedException(
                DomainErrorCodes.InvalidCredentials,
                "That refresh token is expired or has already been used.");
        }

        var user = await dbContext.Users.SingleOrDefaultAsync(row => row.Id == stored.UserId, cancellationToken)
            ?? throw new DomainUnauthorizedException(
                DomainErrorCodes.InvalidCredentials,
                "The account behind that refresh token no longer exists.");

        if (!user.IsActive)
        {
            throw new DomainForbiddenException(
                DomainErrorCodes.AccountDisabled,
                "This account has been deactivated by a workspace administrator.");
        }

        // Rotation: the old token dies as the new one is issued.
        stored.Revoke(timeProvider.GetUtcNow());

        var tenant = await dbContext.Tenants.SingleAsync(row => row.Id == stored.TenantId, cancellationToken);
        return await IssueTokensAsync(user, tenant, cancellationToken);
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = tokenService.HashRefreshToken(request.RefreshToken);

        var stored = await dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            // Signing out an unknown token is not an error: the client's goal is "no session".
            return;
        }

        tenantContext.SetTenant(stored.TenantId);
        stored.Revoke(timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserProfileResponse> ProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(row => row.Id == userId, cancellationToken)
            ?? throw new DomainNotFoundException(DomainErrorCodes.NotFound, "No such user.");

        var tenant = await dbContext.Tenants.SingleAsync(row => row.Id == user.TenantId, cancellationToken);
        return ToProfile(user, tenant);
    }

    /// <summary>
    /// Creates and persists the workspace. Persisting here, not in the caller, is the point: a
    /// tenant that exists only in memory would give the owner a token for a workspace that is not
    /// in the database, and every later request would fail on a row that was never written.
    /// </summary>
    private async Task<Tenant> CreateTenantAsync(string name, string? requestedSlug, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(requestedSlug))
        {
            var slug = requestedSlug.Trim();
            if (!TenantSlug.IsValid(slug))
            {
                throw new DomainValidationException(
                    DomainErrorCodes.InvalidSlug,
                    $"The workspace handle must be {TenantSlug.MinLength}-{TenantSlug.MaxLength} lowercase letters, digits or hyphens, and start with a letter.");
            }

            var taken = await dbContext.Tenants.AnyAsync(tenant => tenant.Slug == slug, cancellationToken);
            if (taken)
            {
                throw new DomainConflictException(
                    DomainErrorCodes.DuplicateSlug,
                    "That workspace handle is already taken. Pick another one.");
            }

            return await PersistAsync(Tenant.Create(name, slug), cancellationToken);
        }

        // No handle asked for: try the name itself, then a numbered suffix until one is free.
        for (var attempt = 0; attempt <= 25; attempt++)
        {
            var candidate = TenantSlug.Suggest(name, attempt);
            if (candidate.Length < TenantSlug.MinLength)
            {
                continue;
            }

            var taken = await dbContext.Tenants.AnyAsync(tenant => tenant.Slug == candidate, cancellationToken);
            if (taken)
            {
                continue;
            }

            return await PersistAsync(Tenant.Create(name, candidate), cancellationToken);
        }

        throw new DomainConflictException(
            DomainErrorCodes.DuplicateSlug,
            "Could not derive a free workspace handle from that name. Send a tenantSlug explicitly.");
    }

    private async Task<Tenant> PersistAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        dbContext.Tenants.Add(tenant);
        await dbContext.SaveChangesAsync(cancellationToken);
        return tenant;
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, Tenant tenant, CancellationToken cancellationToken)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var refreshToken = tokenService.CreateRefreshToken();

        dbContext.RefreshTokens.Add(RefreshToken.Issue(
            user.TenantId,
            user.Id,
            tokenService.HashRefreshToken(refreshToken),
            tokenService.RefreshTokenExpiry()));

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken,
            ToProfile(user, tenant));
    }

    private static UserProfileResponse ToProfile(User user, Tenant tenant) => new(
        user.Id,
        user.TenantId,
        tenant.Name,
        tenant.Slug,
        user.Email,
        user.FullName,
        user.Role,
        Describe(RolePermissions.For(user.Role)));

    /// <summary>Turns the permission flags into the list a client can switch on.</summary>
    private static IReadOnlyList<string> Describe(Permission permissions) =>
        RolePermissions.All
            .Where(permission => (permissions & permission) == permission)
            .Select(permission => permission.ToString())
            .ToList();
}
