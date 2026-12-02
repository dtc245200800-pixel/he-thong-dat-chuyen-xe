using Microsoft.AspNetCore.SignalR;

namespace Ride.NotificationService;

public sealed class TripNotificationHub(ILogger<TripNotificationHub> logger) : Hub
{
    public Task JoinPassenger(string passengerId)
    {
        if (string.IsNullOrWhiteSpace(passengerId))
        {
            throw new HubException("PassengerId is required.");
        }

        logger.LogInformation("Passenger joined their trip notification group");
        return Groups.AddToGroupAsync(Context.ConnectionId, $"passenger:{passengerId}");
    }

    public Task LeavePassenger(string passengerId)
    {
        if (string.IsNullOrWhiteSpace(passengerId))
        {
            throw new HubException("PassengerId is required.");
        }

        return Groups.RemoveFromGroupAsync(Context.ConnectionId, $"passenger:{passengerId}");
    }
}
