using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class OutgoingEmailConfiguration : IEntityTypeConfiguration<OutgoingEmail>
{
    public void Configure(EntityTypeBuilder<OutgoingEmail> builder)
    {
        builder.ToTable("OutgoingEmails");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.To).HasMaxLength(256).IsRequired();
        builder.Property(e => e.ToName).HasMaxLength(200);
        builder.Property(e => e.Subject).HasMaxLength(OutgoingEmail.SubjectMaxLength).IsRequired();
        builder.Property(e => e.HtmlBody).IsRequired();
        builder.Property(e => e.TextBody).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(e => e.LastError).HasMaxLength(OutgoingEmail.MaxErrorLength);

        builder.HasIndex(e => new { e.Status, e.NextAttemptAt });
    }
}

internal sealed class EmailTemplateConfiguration : IEntityTypeConfiguration<EmailTemplate>
{
    public void Configure(EntityTypeBuilder<EmailTemplate> builder)
    {
        builder.ToTable("EmailTemplates");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Kind).HasMaxLength(EmailTemplate.KindMaxLength).IsRequired();
        builder.Property(t => t.Language).HasConversion<string>().HasMaxLength(2).IsRequired();
        builder.Property(t => t.Subject).HasMaxLength(EmailTemplate.SubjectMaxLength).IsRequired();
        builder.Property(t => t.Title).HasMaxLength(EmailTemplate.TitleMaxLength).IsRequired();
        builder.Property(t => t.Intro).HasMaxLength(EmailTemplate.IntroMaxLength).IsRequired();
        builder.Property(t => t.Button).HasMaxLength(EmailTemplate.ButtonMaxLength);
        builder.Property(t => t.Note).HasMaxLength(EmailTemplate.NoteMaxLength);

        builder.Property(t => t.UpdatedById).HasMaxLength(450);
        builder.HasRowVersion();

        builder.HasIndex(t => new { t.Kind, t.Language }).IsUnique();
    }
}