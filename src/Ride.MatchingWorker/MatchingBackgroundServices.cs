using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ride.Contracts;

namespace Ride.MatchingWorker;

public sealed class MatchingService(
    IServiceScopeFactory scopeFactory,
    ILogger<MatchingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                var pending = await db.PendingTrips
                    .OrderBy(trip => trip.RequestedAt)
                    .FirstOrDefaultAsync(stoppingToken);
                if (pending is null)
                {
                    await transaction.RollbackAsync(stoppingToken);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    continue;
                }

                if (await db.CancelledTrips.AnyAsync(item => item.TripId == pending.TripId, stoppingToken))
                {
                    db.PendingTrips.Remove(pending);
                    await db.SaveChangesAsync(stoppingToken);
                    await transaction.CommitAsync(stoppingToken);
                    logger.LogInformation("Discarded cancelled pending trip {TripId}", pending.TripId);
                    continue;
                }

                var driver = await db.Drivers
                    .Where(item => item.IsAvailable)
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(stoppingToken);
                if (driver is null)
                {
                    await transaction.RollbackAsync(stoppingToken);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                var now = DateTimeOffset.UtcNow;
                driver.IsAvailable = false;
                db.Assignments.Add(new TripAssignment
                {
                    TripId = pending.TripId,
                    DriverId = driver.Id,
                    DriverName = driver.Name,
                    Status = TripStatuses.Matched,
                    MatchedAt = now
                });
                var status = new TripStatusChanged(
                    pending.TripId,
                    pending.PassengerId,
                    TripStatuses.Matched,
                    driver.Id,
                    driver.Name,
                    now);
                db.Outbox.Add(new WorkerOutboxMessage
                {
                    RoutingKey = RideMessaging.TripStatusRoutingKey,
                    Payload = JsonSerializer.Serialize(status, RideJson.Options),
                    CreatedAt = now
                });
                db.PendingTrips.Remove(pending);
                await db.SaveChangesAsync(stoppingToken);
                await transaction.CommitAsync(stoppingToken);
                logger.LogInformation("Matched trip {TripId} with driver {DriverId}", pending.TripId, driver.Id);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Trip matching failed; retrying");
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

public sealed class MatchingOutboxPublisher(
    IServiceScopeFactory scopeFactory,
    RabbitMqPublisher publisher,
    ILogger<MatchingOutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
                var message = await db.Outbox
                    .Where(item => item.PublishedAt == null)
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(stoppingToken);
                if (message is null)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
                    continue;
                }

                publisher.PublishEvent(message.RoutingKey, message.Payload);
                message.PublishedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not publish matching outbox message; retrying");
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
