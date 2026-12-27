namespace Platform.Packs.Ticketing.Domain;

/// <summary>
/// Stored by name. Buyers see only <see cref="Published"/>, so a status added later stays hidden until
/// someone decides otherwise.
/// </summary>
public enum EventStatus
{
    /// <summary>Being prepared; buyers cannot see it.</summary>
    Draft = 1,

    /// <summary>Visible to buyers on the organizer's host.</summary>
    Published = 2,
}
