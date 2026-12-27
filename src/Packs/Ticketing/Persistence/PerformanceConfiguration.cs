using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Packs.Ticketing.Domain;

namespace Platform.Packs.Ticketing.Persistence;

internal sealed class PerformanceConfiguration : IEntityTypeConfiguration<Performance>
{
    public void Configure(EntityTypeBuilder<Performance> builder)
    {
        builder.ToTable("ticketing_performances", table =>
        {
            table.HasCheckConstraint("ck_currency_format", """currency COLLATE "C" ~ '^[A-Z]{3}$'""");

            // PostgreSQL raises an error for a zone it does not know, so using the value checks it. The
            // storefront's queries convert with it, and one bad row would break the whole list.
            table.HasCheckConstraint("ck_time_zone_known", "(TIMESTAMPTZ '2000-01-01 00:00:00+00' AT TIME ZONE time_zone) IS NOT NULL");
            table.HasCheckConstraint("ck_venue_not_blank", "btrim(venue) <> ''");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.TimeZone).HasMaxLength(64);
        builder.Property(p => p.Venue).HasMaxLength(300);
        builder.Property(p => p.Currency).HasMaxLength(3);

        builder.HasMany(p => p.TicketTypes).WithOne()
            .HasForeignKey(ticketType => new { ticketType.TenantId, ticketType.PerformanceId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
