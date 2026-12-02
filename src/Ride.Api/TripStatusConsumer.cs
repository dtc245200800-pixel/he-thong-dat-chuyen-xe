using Microsoft.EntityFrameworkCore;
using Ride.Contracts;

namespace Ride.Api;

public sealed class TripStatusConsumer(
    IConfiguration configuration,
    ILogger<TripStatusConsumer> logger,
    IServiceScopeFactory scopeFactory)
    : RabbitMqQueueConsumer<TripStatusChanged>(
        configuration,
        logger,
        RideMessaging.TripApiEventsQueue,
        RideMessaging.TripEventsExchange,
        RideMessaging.TripStatusRoutingKey)
{
    protected override async Task HandleMessageAsync(
        TripStatusChanged message,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TripApiDbContext>();
        var trip = await db.Trips.FindAsync([message.TripId], cancellationToken);
        if (trip is null)
        {
            logger.LogWarning("Ignoring status event for unknown trip {TripId}", message.TripId);
            return;
        }

        if (trip.Status == message.Status)
        {
            return;
        }

        if (!TripStatuses.CanTransition(trip.Status, message.Status))
        {
            logger.LogWarning(
                "Ignoring invalid status event {CurrentStatus} -> {NewStatus} for trip {TripId}",
                trip.Status,
                message.Status,
                message.TripId);
            return;
        }

        trip.Status = message.Status;
        trip.DriverId = message.DriverId ?? trip.DriverId;
        trip.DriverName = message.DriverName ?? trip.DriverName;
        trip.UpdatedAt = message.ChangedAt;
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class TripOutboxPublisher(
    IServiceScopeFactory scopeFactory,
    RabbitMqPublisher publisher,
    ILogger<TripOutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<TripApiDbContext>();
                var message = await db.Outbox
                    .Where(item => item.PublishedAt == null)
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(stoppingToken);
                if (message is null)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
                    continue;
                }

                if (message.Destination == "queue")
                {
                    publisher.PublishToQueue(message.RoutingKey, message.Payload);
                }
                else if (message.Destination == "event")
                {
                    publisher.PublishEvent(message.RoutingKey, message.Payload);
                }
                else
                {
                    throw new InvalidOperationException($"Unknown outbox destination '{message.Destination}'.");
                }

                message.PublishedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not publish trip outbox message; retrying");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
