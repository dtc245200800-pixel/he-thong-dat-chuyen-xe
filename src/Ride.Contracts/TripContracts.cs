using System.Text.Json;

namespace Ride.Contracts;

public static class TripStatuses
{
    public const string Requested = "Requested";
    public const string Matched = "Matched";
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";

    public static bool IsKnown(string status) =>
        status is Requested or Matched or InProgress or Completed or Cancelled;

    public static bool CanTransition(string current, string next) =>
        (current, next) switch
        {
            (Requested, Matched or Cancelled) => true,
            (Matched, InProgress or Cancelled) => true,
            (InProgress, Completed or Cancelled) => true,
            _ => false
        };
}

public static class RideMessaging
{
        public const string TripRequestsQueue = "trip.requests";
        public const string TripEventsExchange = "trip.events";
        public const string TripStatusRoutingKey = "trip.status";
        public const string TripApiEventsQueue = "trip-api.events";
        public const string MatchingEventsQueue = "matching.trip-events";
        public const string NotificationEventsQueue = "notification.trip-events";
}

public sealed record CreateTripRequest(
    string PassengerId,
    string Pickup,
    string Dropoff);

public sealed record UpdateTripStatusRequest(string Status);

public sealed record TripDto(
    Guid Id,
    string PassengerId,
    string Pickup,
    string Dropoff,
    string Status,
    string? DriverId,
    string? DriverName,
    DateTimeOffset RequestedAt,
    DateTimeOffset UpdatedAt);

public sealed record DriverDto(
    string Id,
    string Name,
    string Vehicle,
    bool IsAvailable);

public sealed record TripRequested(
    Guid TripId,
    string PassengerId,
    string Pickup,
    string Dropoff,
    DateTimeOffset RequestedAt);

public sealed record TripStatusChanged(
    Guid TripId,
    string PassengerId,
    string Status,
    string? DriverId,
    string? DriverName,
    DateTimeOffset ChangedAt);

public static class RideJson
{
    public static JsonSerializerOptions Options { get; } =
        new(JsonSerializerDefaults.Web);
}
