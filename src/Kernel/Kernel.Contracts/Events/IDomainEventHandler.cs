namespace Platform.Kernel.Contracts.Events;

/// <summary>
/// Reacts to one type of domain event, asynchronously, after the change that raised it committed.
/// </summary>
/// <remarks>
/// Delivery is at least once. The dispatcher records a receipt when a handler succeeds and skips that
/// handler on redelivery. Database work done through EF Core's <c>DbContext</c> from the handler's scope
/// commits in the same transaction as that receipt. Treat every other effect (an email, a call to
/// another service) as possibly repeated, and use <see cref="DomainEventContext.MessageId"/> as its
/// idempotency key.
/// </remarks>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, DomainEventContext context, CancellationToken cancellationToken);
}
