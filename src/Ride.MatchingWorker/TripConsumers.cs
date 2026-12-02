using Microsoft.EntityFrameworkCore;
using Ride.Contracts;

namespace Ride.MatchingWorker;

public sealed class TripRequestConsumer(
    IConfiguration configuration,
    ILogger<TripRequestConsumer> logger,
    IServiceScopeFactory scopeFactory)
    : RabbitMqQueueConsumer<TripRequested>(configuration, logger, RideMessaging.TripRequestsQueue)
{
    protected override async Task HandleMessageAsync(
        TripRequested message,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
        if (await db.CancelledTrips.AnyAsync(item => item.TripId == message.TripId, cancellationToken))
        {
            return;
        }

        if (await db.Assignments.AnyAsync(item => item.TripId == message.TripId, cancellationToken))
        {
            return;
        }

        if (await db.PendingTrips.AnyAsync(item => item.TripId == message.TripId, cancellationToken))
        {
            return;
        }

        db.PendingTrips.Add(new PendingTrip
        {
            TripId = message.TripId,
            PassengerId = message.PassengerId,
            Pickup = message.Pickup,
            Dropoff = message.Dropoff,
            RequestedAt = message.RequestedAt
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class TripStatusConsumer(
    IConfiguration configuration,
    ILogger<TripStatusConsumer> logger,
    IServiceScopeFactory scopeFactory)
    : RabbitMqQueueConsumer<TripStatusChanged>(
        configuration,
        logger,
        RideMessaging.MatchingEventsQueue,
        RideMessaging.TripEventsExchange,
        RideMessaging.TripStatusRoutingKey)
{
    protected override async Task HandleMessageAsync(
        TripStatusChanged message,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Received trip {TripId} status {Status}",
            message.TripId,
            message.Status);
        if (message.Status is not (TripStatuses.Completed or TripStatuses.Cancelled))
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (message.Status == TripStatuses.Cancelled &&
            !await db.CancelledTrips.AnyAsync(item => item.TripId == message.TripId, cancellationToken))
        {
            db.CancelledTrips.Add(new CancelledTrip
            {
                TripId = message.TripId,
                CancelledAt = message.ChangedAt
            });
        }

        var pending = await db.PendingTrips.FindAsync([message.TripId], cancellationToken);
        if (pending is not null)
        {
            db.PendingTrips.Remove(pending);
        }

        var assignment = await db.Assignments
            .FirstOrDefaultAsync(item => item.TripId == message.TripId, cancellationToken);
        if (assignment is null)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (assignment.Status is TripStatuses.Completed or TripStatuses.Cancelled)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        assignment.Status = message.Status;
        var driver = await db.Drivers.FindAsync([assignment.DriverId], cancellationToken);
        if (driver is not null)
        {
            driver.IsAvailable = true;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
