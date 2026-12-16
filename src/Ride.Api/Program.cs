using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ride.Api;
using Ride.Contracts;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Database") ?? "Data Source=trips.db";
builder.Services.AddDbContext<TripApiDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddHostedService<TripStatusConsumer>();
builder.Services.AddHostedService<TripOutboxPublisher>();
builder.Services.AddHttpClient("matching-worker", client =>
{
    var baseUrl = builder.Configuration["MatchingWorker:BaseUrl"] ?? "http://localhost:8081/";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHttpClient("notification-service", client =>
{
    var baseUrl = builder.Configuration["NotificationService:BaseUrl"] ?? "http://localhost:8082/";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHttpClient("rabbitmq-management", client =>
{
    var baseUrl = builder.Configuration["RabbitMq:ManagementUrl"] ?? "http://localhost:15672/";
    client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : $"{baseUrl}/");
    client.Timeout = TimeSpan.FromSeconds(5);
    var userName = builder.Configuration["RabbitMq:UserName"] ?? "guest";
    var password = builder.Configuration["RabbitMq:Password"] ?? "guest";
    var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}"));
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
});

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TripApiDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapGet("/health/services", async (
    IHttpClientFactory clients,
    TripApiDbContext db,
    CancellationToken cancellationToken) =>
{
    var dependencyChecks = await Task.WhenAll(
        CheckDatabaseHealthAsync(db, cancellationToken),
        CheckServiceHealthAsync("Matching Worker", clients.CreateClient("matching-worker"), cancellationToken),
        CheckServiceHealthAsync("Notification Service", clients.CreateClient("notification-service"), cancellationToken),
        CheckServiceHealthAsync(
            "RabbitMQ",
            clients.CreateClient("rabbitmq-management"),
            cancellationToken,
            "/api/overview"));
    var services = new[]
    {
        new ServiceHealth("Trip API", "healthy", 0, null),
        dependencyChecks[0],
        dependencyChecks[1],
        dependencyChecks[2],
        dependencyChecks[3]
    };
    var healthy = services.All(service => service.Status == "healthy");
    return Results.Json(
        new { status = healthy ? "healthy" : "degraded", checkedAt = DateTimeOffset.UtcNow, services },
        statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});
app.MapGet("/app-config.js", (HttpRequest request, IConfiguration configuration) =>
{
    var notificationBaseUrl = configuration["NotificationService:PublicUrl"];
    if (string.IsNullOrWhiteSpace(notificationBaseUrl))
    {
        notificationBaseUrl = $"{request.Scheme}://{request.Host.Host}:8082";
    }

    var baseUri = new Uri(notificationBaseUrl.EndsWith('/') ? notificationBaseUrl : $"{notificationBaseUrl}/");
    var config = new
    {
        notificationHubUrl = new Uri(baseUri, "hubs/trips").ToString()
    };
    var script = $"window.rideConfig = {JsonSerializer.Serialize(config, RideJson.Options)};";
    return Results.Text(script, "application/javascript");
});

app.MapPost("/trips", async (
    CreateTripRequest request,
    TripApiDbContext db,
    CancellationToken cancellationToken) =>
{
    var errors = new Dictionary<string, string[]>();
    if (string.IsNullOrWhiteSpace(request.PassengerId) || request.PassengerId.Length > 100)
    {
        errors["passengerId"] = ["PassengerId is required and must be at most 100 characters."];
    }

    if (string.IsNullOrWhiteSpace(request.Pickup) || request.Pickup.Length > 300)
    {
        errors["pickup"] = ["Pickup is required and must be at most 300 characters."];
    }

    if (string.IsNullOrWhiteSpace(request.Dropoff) || request.Dropoff.Length > 300)
    {
        errors["dropoff"] = ["Dropoff is required and must be at most 300 characters."];
    }

    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var now = DateTimeOffset.UtcNow;
    var trip = new TripRecord
    {
        Id = Guid.NewGuid(),
        PassengerId = request.PassengerId.Trim(),
        Pickup = request.Pickup.Trim(),
        Dropoff = request.Dropoff.Trim(),
        Status = TripStatuses.Requested,
        RequestedAt = now,
        UpdatedAt = now
    };
    var message = new TripRequested(trip.Id, trip.PassengerId, trip.Pickup, trip.Dropoff, now);
    db.Trips.Add(trip);
    db.Outbox.Add(new OutboxMessage
    {
        Destination = "queue",
        RoutingKey = RideMessaging.TripRequestsQueue,
        Payload = JsonSerializer.Serialize(message, RideJson.Options),
        CreatedAt = now
    });
    await db.SaveChangesAsync(cancellationToken);

    var result = ToDto(trip);
    return Results.Created($"/trips/{trip.Id}", result);
});

app.MapGet("/trips/{id:guid}", async (Guid id, TripApiDbContext db, CancellationToken cancellationToken) =>
{
    var trip = await db.Trips.FindAsync([id], cancellationToken);
    return trip is null ? Results.NotFound() : Results.Ok(ToDto(trip));
});

app.MapGet("/users/{userId}/trips", async (
    string userId,
    TripApiDbContext db,
    CancellationToken cancellationToken) =>
{
    var trips = await db.Trips
        .Where(trip => trip.PassengerId == userId)
        .OrderByDescending(trip => trip.RequestedAt)
        .Select(trip => new TripDto(
            trip.Id,
            trip.PassengerId,
            trip.Pickup,
            trip.Dropoff,
            trip.Status,
            trip.DriverId,
            trip.DriverName,
            trip.RequestedAt,
            trip.UpdatedAt))
        .ToListAsync(cancellationToken);
    return Results.Ok(trips);
});

app.MapPatch("/trips/{id:guid}/status", async (
    Guid id,
    UpdateTripStatusRequest request,
    TripApiDbContext db,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Status) || !TripStatuses.IsKnown(request.Status))
    {
        return Results.BadRequest(new { error = "Unknown trip status." });
    }

    if (request.Status is not (TripStatuses.InProgress or TripStatuses.Completed or TripStatuses.Cancelled))
    {
        return Results.BadRequest(new { error = "Only InProgress, Completed, or Cancelled can be requested by a client." });
    }

    var trip = await db.Trips.FindAsync([id], cancellationToken);
    if (trip is null)
    {
        return Results.NotFound();
    }

    if (!TripStatuses.CanTransition(trip.Status, request.Status))
    {
        return Results.Conflict(new { error = $"Cannot transition a trip from {trip.Status} to {request.Status}." });
    }

    var now = DateTimeOffset.UtcNow;
    trip.Status = request.Status;
    trip.UpdatedAt = now;
    var message = new TripStatusChanged(
        trip.Id,
        trip.PassengerId,
        trip.Status,
        trip.DriverId,
        trip.DriverName,
        now);
    db.Outbox.Add(new OutboxMessage
    {
        Destination = "event",
        RoutingKey = RideMessaging.TripStatusRoutingKey,
        Payload = JsonSerializer.Serialize(message, RideJson.Options),
        CreatedAt = now
    });
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(ToDto(trip));
});

app.MapGet("/drivers/available", async (IHttpClientFactory clients, CancellationToken cancellationToken) =>
{
    try
    {
        var drivers = await clients.CreateClient("matching-worker")
            .GetFromJsonAsync<List<DriverDto>>("/drivers/available", cancellationToken);
        return Results.Ok(drivers ?? []);
    }
    catch (HttpRequestException exception)
    {
        app.Logger.LogError(exception, "Matching worker is unavailable");
        return Results.Problem(
            title: "Driver availability is temporarily unavailable.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
    {
        app.Logger.LogError(exception, "Matching worker request timed out");
        return Results.Problem(
            title: "Driver availability request timed out.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

static TripDto ToDto(TripRecord trip) =>
    new(
        trip.Id,
        trip.PassengerId,
        trip.Pickup,
        trip.Dropoff,
        trip.Status,
        trip.DriverId,
        trip.DriverName,
        trip.RequestedAt,
        trip.UpdatedAt);

static async Task<ServiceHealth> CheckDatabaseHealthAsync(
    TripApiDbContext db,
    CancellationToken cancellationToken)
{
    var stopwatch = System.Diagnostics.Stopwatch.StartNew();
    var canConnect = await db.Database.CanConnectAsync(cancellationToken);
    stopwatch.Stop();
    return canConnect
        ? new ServiceHealth("Trip Database", "healthy", stopwatch.ElapsedMilliseconds, null)
        : new ServiceHealth("Trip Database", "unhealthy", stopwatch.ElapsedMilliseconds, "Không thể kết nối cơ sở dữ liệu.");
}

static async Task<ServiceHealth> CheckServiceHealthAsync(
    string name,
    HttpClient client,
    CancellationToken cancellationToken,
    string healthPath = "/health")
{
    var stopwatch = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        using var response = await client.GetAsync(healthPath, cancellationToken);
        stopwatch.Stop();
        return response.IsSuccessStatusCode
            ? new ServiceHealth(name, "healthy", stopwatch.ElapsedMilliseconds, null)
            : new ServiceHealth(name, "unhealthy", stopwatch.ElapsedMilliseconds, $"HTTP {(int)response.StatusCode}");
    }
    catch (HttpRequestException)
    {
        stopwatch.Stop();
        return new ServiceHealth(name, "unreachable", stopwatch.ElapsedMilliseconds, "Không thể kết nối dịch vụ.");
    }
    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        stopwatch.Stop();
        return new ServiceHealth(name, "timeout", stopwatch.ElapsedMilliseconds, "Dịch vụ phản hồi quá thời gian.");
    }
}

public sealed record ServiceHealth(string Name, string Status, long ResponseTimeMs, string? Detail);

public partial class Program { }
