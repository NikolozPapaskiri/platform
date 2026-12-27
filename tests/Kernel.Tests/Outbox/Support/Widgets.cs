using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Kernel.Contracts.Events;
using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Kernel.Tests.Outbox.Support;

/// <summary>A test-only tenant-owned entity that raises a domain event when created or renamed.</summary>
public sealed class Widget : ITenantOwned, IHasDomainEvents
{
    private readonly List<IDomainEvent> _events = [];

    private Widget()
    {
        Name = string.Empty;
    }

    public Widget(Guid id, string name)
    {
        Id = id;
        Name = name;
        _events.Add(new WidgetRenamed(id, name));
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Name { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _events;

    public void Rename(string name)
    {
        Name = name;
        _events.Add(new WidgetRenamed(Id, name));
    }

    public void ClearDomainEvents() => _events.Clear();
}

public sealed record WidgetRenamed(Guid WidgetId, string Name) : IDomainEvent
{
    public const string EventName = "test.widget-renamed";
}

/// <summary>
/// Maps <see cref="Widget"/> the way a pack maps its entities: a configuration class, declared with
/// <c>AddEntityMappings</c>, that ends up in the platform's one context.
/// </summary>
public sealed class WidgetConfiguration : IEntityTypeConfiguration<Widget>
{
    public void Configure(EntityTypeBuilder<Widget> builder)
    {
        builder.ToTable("test_widgets");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
    }
}
