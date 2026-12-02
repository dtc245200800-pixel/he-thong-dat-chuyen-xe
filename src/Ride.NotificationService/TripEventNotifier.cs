using Microsoft.AspNetCore.SignalR;
using Ride.Contracts;

namespace Ride.NotificationService;

public sealed class TripEventNotifier(
    IConfiguration configuration,
    ILogger<TripEventNotifier> logger,
    IHubContext<TripNotificationHub> hub)
    : RabbitMqQueueConsumer<TripStatusChanged>(
        configuration,
        logger,
        RideMessaging.NotificationEventsQueue,
        RideMessaging.TripEventsExchange,
        RideMessaging.TripStatusRoutingKey)
{
    protected override async Task HandleMessageAsync(
        TripStatusChanged message,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Broadcasting trip {TripId} status {Status} to its passenger",
            message.TripId,
            message.Status);
        await hub.Clients
            .Group($"passenger:{message.PassengerId}")
            .SendAsync("TripStatusChanged", message, cancellationToken);
    }
}
