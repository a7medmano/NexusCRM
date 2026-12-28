using NexusCRM.Domain;
using NexusCRM.Infrastructure.Security;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace NexusCRM.Infrastructure.Persistence;

/// <summary>
/// Creates the two demo tenants the deployed API needs to be worth looking at, and the users
/// that make the role model visible: an owner, an admin, a sales rep and a viewer in one
/// workspace, and a second workspace with its own owner.
///
/// Everything it writes goes through the same domain objects and the same tenant gate as a real
/// request: the seeder sets the tenant context before it writes, so seeding cannot create a row
/// the API itself would have refused.
/// </summary>
public sealed class DatabaseSeeder(
    AppDbContext dbContext,
    TenantContext tenantContext,
    IConfiguration configuration,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    ILogger<DatabaseSeeder> logger)
{
    public const string DemoPasswordKey = "Seed:DemoPassword";

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
        {
            logger.LogInformation("No connection string configured; skipping migrations and seeding.");
            return;
        }

        if (configuration.GetValue("Database:MigrateOnStartup", false))
        {
            logger.LogInformation("Applying migrations.");
            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        if (!configuration.GetValue("Seed:Enabled", false))
        {
            return;
        }

        await SeedAsync(cancellationToken);
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var password = configuration[DemoPasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Seed:Enabled is true but {Key} is empty; nothing was seeded.", DemoPasswordKey);
            return;
        }

        var acme = await EnsureTenantAsync("Acme Robotics", "acme", TenantPlan.Pro, cancellationToken);
        var acmeOwner = await EnsureUserAsync(acme.Id, "owner@acme.test", password, "Mona Adel", UserRole.Owner, cancellationToken);
        await EnsureUserAsync(acme.Id, "admin@acme.test", password, "Omar Khaled", UserRole.Admin, cancellationToken);
        var acmeRep = await EnsureUserAsync(acme.Id, "rep@acme.test", password, "Yara Samir", UserRole.SalesRep, cancellationToken);
        await EnsureUserAsync(acme.Id, "viewer@acme.test", password, "Hany Fouad", UserRole.Viewer, cancellationToken);

        await SeedAcmePipelineAsync(acme.Id, acmeOwner, acmeRep, cancellationToken);

        var globex = await EnsureTenantAsync("Globex Trading", "globex", TenantPlan.Free, cancellationToken);
        var globexOwner = await EnsureUserAsync(globex.Id, "owner@globex.test", password, "Salma Nabil", UserRole.Owner, cancellationToken);
        await SeedGlobexPipelineAsync(globex.Id, globexOwner, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Demo tenants and pipelines are in place.");
    }

    private async Task<Tenant> EnsureTenantAsync(string name, string slug, TenantPlan plan, CancellationToken cancellationToken)
    {
        var existing = await dbContext.Tenants.SingleOrDefaultAsync(tenant => tenant.Slug == slug, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var tenant = Tenant.Create(name, slug, plan);
        dbContext.Tenants.Add(tenant);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded tenant {Slug}.", slug);
        return tenant;
    }

    private async Task<User> EnsureUserAsync(
        Guid tenantId,
        string email,
        string password,
        string fullName,
        UserRole role,
        CancellationToken cancellationToken)
    {
        tenantContext.SetTenant(tenantId);
        var normalised = EmailAddress.Normalise(email);

        var existing = await dbContext.Users.SingleOrDefaultAsync(user => user.Email == normalised, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var user = User.Create(tenantId, normalised, passwordHasher.Hash(password), fullName, role);
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Role} {Email}.", role, normalised);

        await EnqueueWelcomeAsync(tenantId, user, cancellationToken);
        return user;
    }

    private async Task EnqueueWelcomeAsync(Guid tenantId, User user, CancellationToken cancellationToken)
    {
        var deduplicationKey = "welcome:" + user.Id;
        var alreadyQueued = await dbContext.Jobs.AnyAsync(job => job.DeduplicationKey == deduplicationKey, cancellationToken);
        if (alreadyQueued)
        {
            return;
        }

        var payload = "{\"userId\":\"" + user.Id + "\",\"email\":\"" + user.Email + "\"}";
        dbContext.Jobs.Add(JobRecord.Create(
            tenantId,
            JobType.WelcomeEmail,
            payload,
            timeProvider.GetUtcNow(),
            deduplicationKey));
    }

    /// <summary>One workspace's pipeline: five contacts, five deals across the stages, three activities.</summary>
    private async Task SeedAcmePipelineAsync(Guid tenantId, User owner, User rep, CancellationToken cancellationToken)
    {
        tenantContext.SetTenant(tenantId);
        if (await dbContext.Contacts.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();

        var contacts = new[]
        {
            Contact.Create(tenantId, owner.Id, "Hassan Ibrahim", "hassan.ibrahim@cairometal.test", "+20 100 111 2233", "Cairo Metal Works", "Operations Director", "Met at the industrial expo."),
            Contact.Create(tenantId, rep.Id, "Nour El Sayed", "nour.elsayed@nilelogistics.test", "+20 101 222 3344", "Nile Logistics", "Head of Fleet", "Wants a quote for 40 robots."),
            Contact.Create(tenantId, rep.Id, "Dina Fahmy", "dina.fahmy@alextextiles.test", "+20 102 333 4455", "Alex Textiles", "Procurement Lead", null),
            Contact.Create(tenantId, owner.Id, "Karim Mostafa", "karim.mostafa@deltafoods.test", "+20 103 444 5566", "Delta Foods", "Plant Manager", "Renewal due in Q1."),
            Contact.Create(tenantId, rep.Id, "Salma Youssef", "salma.youssef@heliopolispharma.test", "+20 104 555 6677", "Heliopolis Pharma", "Supply Chain Manager", null),
        };
        contacts[0].ChangeStatus(ContactStatus.Customer);
        contacts[3].ChangeStatus(ContactStatus.Customer);
        contacts[1].ChangeStatus(ContactStatus.Qualified);
        dbContext.Contacts.AddRange(contacts);
        await dbContext.SaveChangesAsync(cancellationToken);

        var deals = new[]
        {
            Deal.Create(tenantId, contacts[0].Id, owner.Id, "Assembly line robots - phase 2", 185_000_00, "EGP", DateOnly.FromDateTime(now.AddDays(30).DateTime)),
            Deal.Create(tenantId, contacts[1].Id, rep.Id, "Warehouse fleet pilot", 42_500_00, "EGP", DateOnly.FromDateTime(now.AddDays(14).DateTime)),
            Deal.Create(tenantId, contacts[2].Id, rep.Id, "Textile inspection units", 9_750_00, "EGP", DateOnly.FromDateTime(now.AddDays(45).DateTime)),
            Deal.Create(tenantId, contacts[3].Id, owner.Id, "Packaging line renewal", 31_000_00, "EGP", DateOnly.FromDateTime(now.AddDays(-5).DateTime)),
            Deal.Create(tenantId, contacts[4].Id, rep.Id, "Cold-chain monitoring", 12_400_00, "EGP", null),
        };
        deals[0].MoveToStage(DealStage.Negotiation, now);
        deals[1].MoveToStage(DealStage.Proposal, now);
        deals[2].MoveToStage(DealStage.Qualified, now);
        deals[3].MoveToStage(DealStage.Won, now);
        deals[4].MoveToStage(DealStage.Lost, now);
        dbContext.Deals.AddRange(deals);

        dbContext.Activities.AddRange(
            Activity.Create(tenantId, owner.Id, ActivityType.Call, "Confirm phase 2 budget", now.AddDays(-2), dealId: deals[0].Id),
            Activity.Create(tenantId, rep.Id, ActivityType.Meeting, "Warehouse walkthrough", now.AddDays(3), dealId: deals[1].Id),
            Activity.Create(tenantId, rep.Id, ActivityType.Task, "Send cold-chain spec sheet", now.AddDays(1), contactId: contacts[4].Id));

        dbContext.AuditEvents.Add(AuditEvent.Record(
            tenantId,
            owner.Id,
            "tenant.seeded",
            "tenant",
            tenantId,
            "{\"source\":\"seeder\"}"));

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded the Acme pipeline.");
    }

    private async Task SeedGlobexPipelineAsync(Guid tenantId, User owner, CancellationToken cancellationToken)
    {
        tenantContext.SetTenant(tenantId);
        if (await dbContext.Contacts.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();

        var contacts = new[]
        {
            Contact.Create(tenantId, owner.Id, "Tarek Aziz", "tarek.aziz@globex-imports.test", "+971 50 111 2233", "Globex Imports", "Managing Partner", null),
            Contact.Create(tenantId, owner.Id, "Lina Haddad", "lina.haddad@levantretail.test", "+961 3 222 334", "Levant Retail", "Category Manager", null),
            Contact.Create(tenantId, owner.Id, "Omar Sultan", "omar.sultan@gulfmarine.test", "+966 55 333 4455", "Gulf Marine", "Fleet Buyer", null),
        };
        dbContext.Contacts.AddRange(contacts);
        await dbContext.SaveChangesAsync(cancellationToken);

        var deals = new[]
        {
            Deal.Create(tenantId, contacts[0].Id, owner.Id, "Port automation study", 26_000_00, "USD", DateOnly.FromDateTime(now.AddDays(21).DateTime)),
            Deal.Create(tenantId, contacts[2].Id, owner.Id, "Marine inspection drones", 88_500_00, "USD", DateOnly.FromDateTime(now.AddDays(60).DateTime)),
        };
        deals[0].MoveToStage(DealStage.Proposal, now);
        dbContext.Deals.AddRange(deals);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded the Globex pipeline.");
    }
}
