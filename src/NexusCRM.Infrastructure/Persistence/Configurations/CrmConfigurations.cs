using NexusCRM.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NexusCRM.Infrastructure.Persistence.Configurations;

public sealed class ContactConfiguration : IEntityTypeConfiguration<Contact>
{
    public void Configure(EntityTypeBuilder<Contact> builder)
    {
        builder.ToTable("contacts");
        builder.HasKey(contact => contact.Id);

        builder.Property(contact => contact.TenantId).IsRequired();
        builder.Property(contact => contact.FullName).HasMaxLength(Contact.NameMaxLength).IsRequired();
        builder.Property(contact => contact.Email).HasMaxLength(EmailAddress.MaxLength).IsRequired();
        builder.Property(contact => contact.Phone).HasMaxLength(32);
        builder.Property(contact => contact.Company).HasMaxLength(Contact.CompanyMaxLength);
        builder.Property(contact => contact.JobTitle).HasMaxLength(Contact.CompanyMaxLength);
        builder.Property(contact => contact.Notes).HasMaxLength(Contact.NotesMaxLength);
        builder.Property(contact => contact.Status).HasConversion<string>().HasMaxLength(16).IsRequired();

        // Every index leads with TenantId: the query filter is always on it, so a leading tenant
        // column is what makes the index usable for the only queries this app runs.
        builder.HasIndex(contact => new { contact.TenantId, contact.Email });
        builder.HasIndex(contact => new { contact.TenantId, contact.Status });
        builder.HasIndex(contact => new { contact.TenantId, contact.OwnerUserId });
    }
}

public sealed class DealConfiguration : IEntityTypeConfiguration<Deal>
{
    public void Configure(EntityTypeBuilder<Deal> builder)
    {
        builder.ToTable("deals");
        builder.HasKey(deal => deal.Id);

        builder.Property(deal => deal.TenantId).IsRequired();
        builder.Property(deal => deal.Title).HasMaxLength(Deal.TitleMaxLength).IsRequired();
        builder.Property(deal => deal.AmountMinor).IsRequired();
        builder.Property(deal => deal.Currency).HasMaxLength(3).IsRequired();
        builder.Property(deal => deal.Stage).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(deal => deal.ExpectedCloseDate);

        builder.HasIndex(deal => new { deal.TenantId, deal.Stage });
        builder.HasIndex(deal => new { deal.TenantId, deal.ContactId });
        builder.HasIndex(deal => new { deal.TenantId, deal.OwnerUserId });
    }
}

public sealed class ActivityConfiguration : IEntityTypeConfiguration<Activity>
{
    public void Configure(EntityTypeBuilder<Activity> builder)
    {
        builder.ToTable("activities");
        builder.HasKey(activity => activity.Id);

        builder.Property(activity => activity.TenantId).IsRequired();
        builder.Property(activity => activity.Type).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(activity => activity.Subject).HasMaxLength(Activity.SubjectMaxLength).IsRequired();
        builder.Property(activity => activity.Notes).HasMaxLength(Activity.NotesMaxLength);
        builder.Property(activity => activity.DueAt).IsRequired();

        builder.HasIndex(activity => new { activity.TenantId, activity.DueAt });
        builder.HasIndex(activity => new { activity.TenantId, activity.DealId });
    }
}
