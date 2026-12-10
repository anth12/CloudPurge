using Microsoft.Extensions.Configuration;
using NUnit.Framework;
using Our.Umbraco.CloudPurge;

namespace Our.Umbraco.CloudPurge.Tests;

public sealed class CloudPurgeOptionsTests
{
    [Test]
    public void FiltersUseAliasesAndExclusionsWin()
    {
        var options = new CloudPurgeOptions
        {
            IncludedContentTypes = "article, landingPage",
            ExcludedContentTypes = "landingPage"
        };

        Assert.Multiple(() =>
        {
            Assert.That(options.Allows("article"), Is.True);
            Assert.That(options.Allows("landingPage"), Is.False);
            Assert.That(options.Allows("other"), Is.False);
        });
    }

    [Test]
    public void BindsMultipleDomainConfigurations()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CloudPurge:Cloudflare:Domains:0:Domain"] = "first.example",
            ["CloudPurge:Cloudflare:Domains:0:ZoneId"] = "first-zone",
            ["CloudPurge:Cloudflare:Domains:0:ApiToken"] = "first-token",
            ["CloudPurge:Cloudflare:Domains:1:Domain"] = "second.example",
            ["CloudPurge:Cloudflare:Domains:1:ZoneId"] = "second-zone",
            ["CloudPurge:Cloudflare:Domains:1:ApiToken"] = "second-token"
        }).Build();

        var options = configuration.GetSection(CloudPurgeOptions.SectionName).Get<CloudPurgeOptions>();

        Assert.That(options, Is.Not.Null);
        Assert.That(options!.Cloudflare.IsValid(), Is.True);
        Assert.That(options.Cloudflare.ForHost("SECOND.EXAMPLE"), Is.EqualTo(("second-zone", "second-token")));
        Assert.That(options.Cloudflare.ForHost("missing.example"), Is.Null);
    }

    [Test]
    public void ValidatesSingleAndMultipleDomainConfigurations()
    {
        var legacy = new CloudflareOptions { ZoneId = "zone", ApiToken = "token" };
        var single = new CloudflareOptions { Domain = "example.com", ZoneId = "zone", ApiToken = "token" };
        var duplicate = new CloudflareOptions
        {
            Domains =
            [
                new() { Domain = "example.com", ZoneId = "one", ApiToken = "one" },
                new() { Domain = "EXAMPLE.COM.", ZoneId = "two", ApiToken = "two" }
            ]
        };
        var mixed = new CloudflareOptions
        {
            ZoneId = "fallback",
            ApiToken = "fallback",
            Domains = [new() { Domain = "example.com", ZoneId = "zone", ApiToken = "token" }]
        };

        Assert.Multiple(() =>
        {
            Assert.That(legacy.IsValid(), Is.True);
            Assert.That(single.IsValid(), Is.True);
            Assert.That(single.ForHost("WWW.EXAMPLE.COM"), Is.EqualTo(("zone", "token")));
            Assert.That(single.ForHost("other.example"), Is.Null);
            Assert.That(duplicate.IsValid(), Is.False);
            Assert.That(mixed.IsValid(), Is.False);
            Assert.That(new CloudflareOptions { Domain = "https://example.com", ZoneId = "zone", ApiToken = "token" }
                .IsValid(), Is.False);
        });
    }

    [Test]
    public void RoutesSubdomainsToTheirZoneAndPrefersMoreSpecificConfigurations()
    {
        var options = new CloudflareOptions
        {
            Domains =
            [
                new() { Domain = "test.com", ZoneId = "com-zone", ApiToken = "com-token" },
                new() { Domain = "test.org", ZoneId = "org-zone", ApiToken = "org-token" },
                new() { Domain = "special.test.com", ZoneId = "special-zone", ApiToken = "special-token" }
            ]
        };

        Assert.Multiple(() =>
        {
            Assert.That(options.IsValid(), Is.True);
            Assert.That(options.ForHost("test.com"), Is.EqualTo(("com-zone", "com-token")));
            Assert.That(options.ForHost("EXAMPLE.TEST.COM"), Is.EqualTo(("com-zone", "com-token")));
            Assert.That(options.ForHost("www.test.org"), Is.EqualTo(("org-zone", "org-token")));
            Assert.That(options.ForHost("special.test.com"), Is.EqualTo(("special-zone", "special-token")));
            Assert.That(options.ForHost("www.special.test.com"), Is.EqualTo(("special-zone", "special-token")));
            Assert.That(options.ForHost("nottest.com"), Is.Null);
            Assert.That(options.ForHost("test.com.evil.org"), Is.Null);
        });
    }
}
