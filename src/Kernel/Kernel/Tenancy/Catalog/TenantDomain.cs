using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Kernel.Tenancy.Catalog;

/// <summary>
/// Maps a host name (for example <c>tickets.organizer.example</c>) to the tenant it serves. A host
/// belongs to at most one tenant; a tenant may have several hosts.
/// </summary>
/// <remarks>
/// Carries a <c>TenantId</c> but is catalog data, not tenant-owned: it is how a tenant is found in
/// the first place, so it must be readable before any tenant is resolved.
/// </remarks>
[TenantCatalog]
public sealed class TenantDomain
{
    private TenantDomain()
    {
        Host = string.Empty;
    }

    public TenantDomain(string host, TenantId tenantId)
    {
        Host = NormalizeHost(host);

        // Checked after normalising: "." would otherwise become an empty host, which a request without
        // a Host header matches. A port, scheme, or path would never match any request.
        if (string.IsNullOrWhiteSpace(Host) || Host.AsSpan().ContainsAny(":/ "))
        {
            throw new ArgumentException($"'{host}' is not a host name (no scheme, port, or path).", nameof(host));
        }

        TenantId = tenantId;
    }

    /// <summary>The host name in the form <see cref="NormalizeHost"/> produces; lookups compare it exactly.</summary>
    public string Host { get; private set; }

    public TenantId TenantId { get; private set; }

    /// <summary>
    /// The one form in which hosts are stored and looked up: lower case (host names are
    /// case-insensitive), without the trailing dot of a fully qualified name.
    /// </summary>
    public static string NormalizeHost(string host)
    {
        ArgumentNullException.ThrowIfNull(host);

        var lower = host.ToLowerInvariant();
        return lower.EndsWith('.') ? lower[..^1] : lower;
    }
}
