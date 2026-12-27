using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Packs.Ticketing.Domain;

namespace Platform.Packs.Ticketing.Persistence;

/// <summary>
/// Table names carry the pack's name: all packs share one database schema, and names like "events" are
/// ones another pack would want too.
/// </summary>
/// <remarks>
/// The check constraints are the real guard on this data, because the operator script writes it with
/// SQL. <c>COLLATE "C"</c> makes <c>[a-z]</c> mean the ASCII letters in every database.
/// </remarks>
internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("ticketing_events", table =>
        {
            table.HasCheckConstraint("ck_slug_format", """slug COLLATE "C" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'""");
            table.HasCheckConstraint("ck_name_not_blank", "btrim(name) <> ''");
            table.HasCheckConstraint("ck_status_known", "status IN ('Draft', 'Published')");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Slug).HasMaxLength(80);
        builder.Property(e => e.Name).HasMaxLength(200);
        builder.Property(e => e.Description).HasMaxLength(5000);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(e => new { e.TenantId, e.Slug }).IsUnique();

        builder.HasMany(e => e.Performances).WithOne()
            .HasForeignKey(performance => new { performance.TenantId, performance.EventId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
