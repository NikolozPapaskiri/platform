using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Packs.Ticketing.Domain;

namespace Platform.Packs.Ticketing.Persistence;

internal sealed class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
    public void Configure(EntityTypeBuilder<TicketType> builder)
    {
        builder.ToTable("ticketing_ticket_types", table =>
        {
            // No free tickets yet: checkout always goes through a payment provider. Allowing zero later
            // only loosens this constraint; forbidding it later would meet rows that break it.
            table.HasCheckConstraint("ck_price_positive", "price_minor > 0");
            table.HasCheckConstraint("ck_capacity_positive", "capacity > 0");
            table.HasCheckConstraint("ck_name_not_blank", "btrim(name) <> ''");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(100);

        // Buyers choose by name, so two alike in one performance would be a mistake.
        builder.HasIndex(t => new { t.TenantId, t.PerformanceId, t.Name }).IsUnique();
    }
}
