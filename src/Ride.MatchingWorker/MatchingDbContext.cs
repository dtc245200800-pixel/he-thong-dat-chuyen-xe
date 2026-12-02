using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ride.MatchingWorker;

public sealed class MatchingDbContext(DbContextOptions<MatchingDbContext> options) : DbContext(options)
{
    public DbSet<DriverRecord> Drivers => Set<DriverRecord>();
    public DbSet<PendingTrip> PendingTrips => Set<PendingTrip>();
    public DbSet<CancelledTrip> CancelledTrips => Set<CancelledTrip>();
    public DbSet<TripAssignment> Assignments => Set<TripAssignment>();
    public DbSet<WorkerOutboxMessage> Outbox => Set<WorkerOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
            value => value.UtcDateTime.Ticks,
            value => new DateTimeOffset(new DateTime(value, DateTimeKind.Utc)));
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            if (property.ClrType == typeof(DateTimeOffset) ||
                Nullable.GetUnderlyingType(property.ClrType) == typeof(DateTimeOffset))
            {
                property.SetValueConverter(dateTimeOffsetConverter);
            }
        }

        modelBuilder.Entity<DriverRecord>().HasKey(driver => driver.Id);
        modelBuilder.Entity<PendingTrip>().HasKey(trip => trip.TripId);
        modelBuilder.Entity<CancelledTrip>().HasKey(trip => trip.TripId);
        modelBuilder.Entity<TripAssignment>().HasKey(assignment => assignment.TripId);
        modelBuilder.Entity<WorkerOutboxMessage>().HasKey(message => message.Id);
        modelBuilder.Entity<WorkerOutboxMessage>().HasIndex(message => new { message.PublishedAt, message.Id });
    }
}

public sealed class DriverRecord
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string Vehicle { get; set; }
    public bool IsAvailable { get; set; }
}

public sealed class PendingTrip
{
    public Guid TripId { get; set; }
    public required string PassengerId { get; set; }
    public required string Pickup { get; set; }
    public required string Dropoff { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
}

public sealed class CancelledTrip
{
    public Guid TripId { get; set; }
    public DateTimeOffset CancelledAt { get; set; }
}

public sealed class TripAssignment
{
    public Guid TripId { get; set; }
    public required string DriverId { get; set; }
    public required string DriverName { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset MatchedAt { get; set; }
}

public sealed class WorkerOutboxMessage
{
    public long Id { get; set; }
    public required string RoutingKey { get; set; }
    public required string Payload { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
