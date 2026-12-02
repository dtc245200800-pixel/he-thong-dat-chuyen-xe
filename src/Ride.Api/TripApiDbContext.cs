using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ride.Api;

public sealed class TripApiDbContext(DbContextOptions<TripApiDbContext> options) : DbContext(options)
{
    public DbSet<TripRecord> Trips => Set<TripRecord>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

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

        modelBuilder.Entity<TripRecord>().HasKey(trip => trip.Id);
        modelBuilder.Entity<TripRecord>().HasIndex(trip => new { trip.PassengerId, trip.RequestedAt });
        modelBuilder.Entity<OutboxMessage>().HasKey(message => message.Id);
        modelBuilder.Entity<OutboxMessage>().HasIndex(message => new { message.PublishedAt, message.Id });
    }
}

public sealed class TripRecord
{
    public Guid Id { get; set; }
    public required string PassengerId { get; set; }
    public required string Pickup { get; set; }
    public required string Dropoff { get; set; }
    public required string Status { get; set; }
    public string? DriverId { get; set; }
    public string? DriverName { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class OutboxMessage
{
    public long Id { get; set; }
    public required string Destination { get; set; }
    public required string RoutingKey { get; set; }
    public required string Payload { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
