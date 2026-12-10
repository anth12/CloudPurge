using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Our.Umbraco.CloudPurge;

namespace Our.Umbraco.CloudPurge.Tests;

public sealed class CloudflareClientTests
{
    [Test]
    public async Task PurgeUsesScopedBearerTokenAndDeduplicatesUrls()
    {
        var calls = new List<(Uri Uri, string? Authorization, string Body)>();
        using var http = new HttpClient(new Handler(async request =>
        {
            calls.Add((request.RequestUri!, request.Headers.Authorization?.ToString(),
                await request.Content!.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"success\":true}") };
        }));
        var client = CreateClient(http);

        var count = await client.PurgeAsync(new[] { "https://example.com/a", "https://example.com/a", "/relative" });

        Assert.That(count, Is.EqualTo(1));
        Assert.That(calls, Has.Count.EqualTo(1));
        Assert.That(calls[0].Uri.AbsoluteUri, Is.EqualTo("https://api.cloudflare.com/client/v4/zones/zone/purge_cache"));
        Assert.That(calls[0].Authorization, Is.EqualTo("Bearer secret"));
        Assert.That(calls[0].Body, Does.Contain("https://example.com/a"));
    }

    [Test]
    public async Task PurgeRoutesEachHostToItsOwnZoneAndSkipsUnknownHosts()
    {
        var calls = new List<(string Zone, string? Authorization, string[] Urls)>();
        using var http = new HttpClient(new Handler(async request =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            calls.Add((request.RequestUri!.Segments[^2].TrimEnd('/'), request.Headers.Authorization?.ToString(),
                body.RootElement.GetProperty("files").EnumerateArray().Select(file => file.GetString()!).ToArray()));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"success\":true}") };
        }));
        var options = new CloudPurgeOptions
        {
            Cloudflare = new CloudflareOptions
            {
                Domains =
                [
                    new() { Domain = "first.example", ZoneId = "first-zone", ApiToken = "first-token" },
                    new() { Domain = "second.example", ZoneId = "second-zone", ApiToken = "second-token" }
                ]
            }
        };
        var logger = new RecordingLogger();

        var count = await CreateClient(http, logger, options).PurgeAsync(
            ["https://first.example/a", "https://SECOND.EXAMPLE/b", "https://first.example/c",
                "https://unknown.example/d", "https://first.example/a"]);

        Assert.That(count, Is.EqualTo(3));
        Assert.That(calls, Has.Count.EqualTo(2));
        Assert.That(calls.Single(call => call.Zone == "first-zone"), Is.EqualTo(
            ("first-zone", "Bearer first-token", new[] { "https://first.example/a", "https://first.example/c" })));
        Assert.That(calls.Single(call => call.Zone == "second-zone"), Is.EqualTo(
            ("second-zone", "Bearer second-token", new[] { "https://SECOND.EXAMPLE/b" })));
        Assert.That(logger.Warnings, Has.Count.EqualTo(1));
        Assert.That(logger.Warnings[0], Does.Contain("unknown.example"));
    }

    [Test]
    public void PurgeRejectsCloudflareFailure()
    {
        var logger = new RecordingLogger();
        using var http = new HttpClient(new Handler(_ => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"success\":false,\"errors\":[{\"code\":1003,\"message\":\"Invalid URL\"}]}")
            })));

        var exception = Assert.ThrowsAsync<HttpRequestException>(async () =>
            await CreateClient(http, logger).PurgeAsync(new[] { "https://example.com/a", "https://example.com/b" }));

        Assert.That(exception!.Message, Does.Contain("1003: Invalid URL"));
        Assert.That(logger.Messages, Has.Count.EqualTo(1));
        Assert.That(logger.Messages[0], Does.Contain("https://example.com/a"));
        Assert.That(logger.Messages[0], Does.Contain("https://example.com/b"));
        Assert.That(logger.Messages[0], Does.Contain("1003: Invalid URL"));
    }

    [Test]
    public void PurgeLogsHttpFailureWithUrlsAndCloudflareReason()
    {
        var logger = new RecordingLogger();
        using var http = new HttpClient(new Handler(_ => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"success\":false,\"errors\":[{\"code\":1000,\"message\":\"Invalid zone\"}]}")
            })));

        var exception = Assert.ThrowsAsync<HttpRequestException>(async () =>
            await CreateClient(http, logger).PurgeAsync(new[] { "https://example.com/a" }));

        Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(logger.Messages, Has.Count.EqualTo(1));
        Assert.That(logger.Messages[0], Does.Contain("https://example.com/a"));
        Assert.That(logger.Messages[0], Does.Contain("HTTP 400"));
        Assert.That(logger.Messages[0], Does.Contain("1000: Invalid zone"));
    }

    [Test]
    public async Task PurgeSplitsLargeSetsIntoBatches()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{\"success\":true}") });
        }));

        var count = await CreateClient(http).PurgeAsync(
            Enumerable.Range(0, 201).Select(i => $"https://example.com/{i}"));

        Assert.That(count, Is.EqualTo(201));
        Assert.That(calls, Is.EqualTo(3));
    }

    [Test]
    public async Task PurgeRetriesRateLimits()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler(_ =>
        {
            calls++;
            return Task.FromResult(calls == 1
                ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero) }
                }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"success\":true}")
                });
        }));

        Assert.That(await CreateClient(http).PurgeAsync(new[] { "https://example.com/a" }), Is.EqualTo(1));
        Assert.That(calls, Is.EqualTo(2));
    }

    private static CloudflareClient CreateClient(HttpClient http, ILogger<CloudflareClient>? logger = null,
        CloudPurgeOptions? options = null) => new(http,
        Options.Create(options ?? new CloudPurgeOptions { Cloudflare = new CloudflareOptions { ApiToken = "secret", ZoneId = "zone" } }),
        logger ?? NullLogger<CloudflareClient>.Instance);

    private sealed class RecordingLogger : ILogger<CloudflareClient>
    {
        public List<string> Messages { get; } = [];
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
                Messages.Add(formatter(state, exception));
            if (logLevel == LogLevel.Warning)
                Warnings.Add(formatter(state, exception));
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handle(request);
    }
}
