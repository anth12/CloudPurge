namespace Our.Umbraco.CloudPurge;

public sealed class CloudPurgeOptions
{
    public const string SectionName = "CloudPurge";

    public CloudflareOptions Cloudflare { get; set; } = new();
    public bool AutomaticPurgeEnabled { get; set; } = true;
    public string IncludedContentTypes { get; set; } = "";
    public string ExcludedContentTypes { get; set; } = "";

    public bool Allows(string alias)
    {
        static HashSet<string> Parse(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var excluded = Parse(ExcludedContentTypes);
        var included = Parse(IncludedContentTypes);
        return !excluded.Contains(alias) && (included.Count == 0 || included.Contains(alias));
    }
}

public sealed class CloudflareOptions
{
    // A single domain may use these fields directly. Omitting Domain preserves the
    // original single-zone configuration, which applies to every published host.
    public string Domain { get; set; } = "";
    public string ApiToken { get; set; } = "";
    public string ZoneId { get; set; } = "";
    public List<CloudflareDomainOptions> Domains { get; set; } = [];

    internal bool IsValid()
    {
        if (Domains is null)
            return false;

        if (Domains.Count == 0)
            return !string.IsNullOrWhiteSpace(ApiToken)
                && !string.IsNullOrWhiteSpace(ZoneId)
                && (string.IsNullOrEmpty(Domain) || IsHost(Domain));

        return string.IsNullOrEmpty(Domain)
            && string.IsNullOrEmpty(ApiToken)
            && string.IsNullOrEmpty(ZoneId)
            && Domains.All(domain => domain is not null
                && IsHost(domain.Domain)
                && !string.IsNullOrWhiteSpace(domain.ApiToken)
                && !string.IsNullOrWhiteSpace(domain.ZoneId))
            && Domains.Select(domain => domain.Domain.TrimEnd('.'))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == Domains.Count;
    }

    internal (string ZoneId, string ApiToken)? ForHost(string host)
    {
        if (Domains.Count == 0)
            return string.IsNullOrEmpty(Domain) || HostEquals(Domain, host)
                ? (ZoneId, ApiToken)
                : null;

        var domain = Domains.FirstOrDefault(domain => HostEquals(domain.Domain, host));
        return domain is null ? null : (domain.ZoneId, domain.ApiToken);
    }

    private static bool IsHost(string? host) => !string.IsNullOrWhiteSpace(host)
        && host == host.Trim()
        && Uri.CheckHostName(host.TrimEnd('.')) == UriHostNameType.Dns;

    private static bool HostEquals(string? configured, string actual) => configured is not null
        && string.Equals(configured.TrimEnd('.'), actual.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
}

public sealed class CloudflareDomainOptions
{
    public string Domain { get; set; } = "";
    public string ApiToken { get; set; } = "";
    public string ZoneId { get; set; } = "";
}
