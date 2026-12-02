using Ride.NotificationService;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<TripEventNotifier>();

var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapHub<TripNotificationHub>("/hubs/trips");
app.Run();
