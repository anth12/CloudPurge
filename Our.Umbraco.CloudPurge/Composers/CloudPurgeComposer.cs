using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Notifications;

namespace Our.Umbraco.CloudPurge;

public sealed class CloudPurgeComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddOptions<CloudPurgeOptions>()
            .BindConfiguration(CloudPurgeOptions.SectionName)
            .Validate(options => options.Cloudflare is { } cloudflare && cloudflare.IsValid(),
                "CloudPurge requires a valid Cloudflare ZoneId and ApiToken for one domain, or unique Domains entries with a Domain, ZoneId and ApiToken each. Do not mix the two formats.")
            .ValidateOnStart();

        builder.Services.AddHttpClient<CloudflareClient>();
        builder.Services.AddTransient<CloudPurgeService>();
        builder.AddNotificationAsyncHandler<ContentPublishingNotification, ContentPublishingHandler>();
        builder.AddNotificationAsyncHandler<ContentPublishedNotification, ContentPublishedHandler>();
        builder.AddNotificationAsyncHandler<ContentUnpublishingNotification, ContentUnpublishingHandler>();
        builder.AddNotificationAsyncHandler<ContentUnpublishedNotification, ContentUnpublishedHandler>();
        builder.AddNotificationAsyncHandler<ContentMovingNotification, ContentMovingHandler>();
        builder.AddNotificationAsyncHandler<ContentMovedNotification, ContentMovedHandler>();
        builder.AddNotificationAsyncHandler<ContentMovingToRecycleBinNotification, ContentMovingToRecycleBinHandler>();
        builder.AddNotificationAsyncHandler<ContentMovedToRecycleBinNotification, ContentMovedToRecycleBinHandler>();
    }
}
