using System.Text.RegularExpressions;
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
public sealed partial class TenantDomain
{
    /// <summary>
    /// A host in the stored form: lower-case ASCII letters, digits, dots and hyphens, starting and
    /// ending with a letter or digit. Internationalised names (<c>xn--</c>) are refused until M4: ASP.NET
    /// Core decodes them, so a stored one would match no request. Written so that .NET and PostgreSQL
    /// read it the same way.
    /// </summary>
    internal const string HostPattern = @"^(?!xn--)(?!.*\.xn--)[a-z0-9]([a-z0-9.-]*[a-z0-9])?$";

    private TenantDomain()
    {
        Host = string.Empty;
    }

    public TenantDomain(string host, TenantId tenantId)
    {
        Host = NormalizeHost(host);

        // Checked after normalising: "." would otherwise become an empty host, which a request without
        // a Host header matches. A port, scheme, or path would never match any request.
        // The database checks the same pattern, for hosts added with SQL.
        if (!HostFormat().IsMatch(Host))
        {
            throw new ArgumentException($"'{host}' is not a supported host name (ASCII letters; no scheme, port, path, or xn-- label).", nameof(host));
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

    // \z as well as the pattern's own $: in .NET, $ also matches before a final line break.
    [GeneratedRegex("(?:" + HostPattern + @")\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostFormat();
}
