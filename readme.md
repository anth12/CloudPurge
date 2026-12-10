# CloudPurge

[![NuGet version](https://badge.fury.io/nu/CloudPurge.svg)](https://www.nuget.org/packages/CloudPurge)

CloudPurge clears Cloudflare cache when Umbraco content is published, unpublished, or moved. Editors can also purge one page or a page and its descendants from the Content menu.

## Requirements

- Umbraco 17 or 18 on .NET 10
- A Cloudflare API token with **Cache Purge** permission scoped to the required zone

## Configuration

Install the `CloudPurge` NuGet package and supply these settings through environment variables or your deployment's secret manager:

| Environment variable | Purpose |
| --- | --- |
| `CloudPurge__Cloudflare__ApiToken` | Cloudflare API token (secret) |
| `CloudPurge__Cloudflare__ZoneId` | Cloudflare zone ID |
| `CloudPurge__Cloudflare__Domain` | Optional zone domain for a single zone, such as `test.com`; includes its subdomains |

The application validates the configuration at startup. Keep tokens out of source control, browser code, and checked-in `appsettings.json`. For local development, use .NET user secrets:

```powershell
dotnet user-secrets set "CloudPurge:Cloudflare:ApiToken" "<token>" --project <your-website-project>
dotnet user-secrets set "CloudPurge:Cloudflare:ZoneId" "<zone-id>" --project <your-website-project>
dotnet user-secrets set "CloudPurge:Cloudflare:Domain" "test.com" --project <your-website-project>
```

For multiple Cloudflare zones, configure one entry per zone domain. For example, `test.com` and `example.test.com` share the `test.com` entry, while `test.org` uses a second entry:

```json
{
  "CloudPurge": {
    "Cloudflare": {
      "Domains": [
        { "Domain": "test.com", "ZoneId": "<test-com-zone-id>", "ApiToken": "<test-com-token>" },
        { "Domain": "test.org", "ZoneId": "<test-org-zone-id>", "ApiToken": "<test-org-token>" }
      ]
    }
  }
}
```

Supply the real tokens through a secret manager, for example `CloudPurge__Cloudflare__Domains__0__ApiToken` and `CloudPurge__Cloudflare__Domains__1__ApiToken`. Do not combine `Domains` with the single-zone `Domain`, `ZoneId`, or `ApiToken` fields. Matching ignores case and includes the configured domain and its subdomains. A more specific entry takes priority if a subdomain has a separate Cloudflare zone. URLs outside the configured domains are skipped and logged.

Optional settings can also be supplied as environment variables:

| Environment variable | Default | Purpose |
| --- | --- | --- |
| `CloudPurge__AutomaticPurgeEnabled` | `true` | Automatic purging for content changes |
| `CloudPurge__IncludedContentTypes` | empty | Comma-separated document type aliases to include |
| `CloudPurge__ExcludedContentTypes` | empty | Comma-separated aliases to exclude; exclusions take priority |

CloudPurge submits absolute published URLs. Configure Umbraco hostnames for every public site and culture so those URLs match the URLs cached by Cloudflare. Only published pages are purged; content without an absolute URL is skipped. A successful Cloudflare response means it accepted the purge request, not that a URL was cached.

## Release / migration note: multi-tenant configuration

Existing single-zone `CloudPurge:Cloudflare:ZoneId` and `CloudPurge:Cloudflare:ApiToken` settings continue to work and apply to all published hosts. For an explicit zone domain, add `CloudPurge:Cloudflare:Domain`; it now also matches subdomains. To purge multiple zones with different Cloudflare credentials, replace the single-zone fields with the `CloudPurge:Cloudflare:Domains` array shown above. Map each zone domain to its zone and token; hosts outside those domains are skipped.

## Upgrading from the Umbraco 8 package

Version 1 is a replacement package for Umbraco 17+. The XML `Config/CloudPurge.config` file is no longer read. Transfer the zone ID to `CloudPurge__Cloudflare__ZoneId`, create a zone-scoped API token for `CloudPurge__Cloudflare__ApiToken`, and remove the old XML file from deployments. The settings dashboard and zone-wide purge control have been removed. Manual per-page purging remains available in the Content menu. If an old global API key was exposed through the previous settings UI, rotate it in Cloudflare.

## Development

Use the .NET 10 SDK and Node.js 22. Build the backoffice client before building, testing, or packing the .NET project:

```powershell
cd Our.Umbraco.CloudPurge/Client
npm ci
npm run build
cd ../..
dotnet test Our.Umbraco.CloudPurge.Tests/Our.Umbraco.CloudPurge.Tests.csproj
```

The Vite build writes the package manifest and JavaScript to `Our.Umbraco.CloudPurge/wwwroot/App_Plugins/CloudPurge`. During frontend development, run `npm run watch` from the `Client` directory. The Razor class library packs the generated static web assets; there are no custom MSBuild copy targets. To check a newer Umbraco version, pass `-p:UmbracoVersion=18.1.1` to restore, build, and test. The minimum referenced version is 17.0.2; CI checks current Umbraco 17 and 18 releases.

## Publishing

Configure a [NuGet.org trusted publishing profile](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) in the publisher account using your GitHub repository owner, repository `CloudPurge`, workflow file `main.yml`, and GitHub environment `production`. The `production` GitHub environment must exist. No GitHub repository variable or long-lived NuGet API key is needed.

To publish, update `<Version>` in `Our.Umbraco.CloudPurge/Our.Umbraco.CloudPurge.csproj`, then push a matching `v<version>` tag (for example, `v1.0.0-preview1`). The workflow builds the frontend, tests against Umbraco 17 and 18, packs the release, requests a temporary NuGet key through GitHub OIDC, and pushes the package. Branch and pull request builds only test and pack locally.
