using Ride.NotificationService;

var builder = WebApplication.CreateBuilder(args);
var webOrigin = builder.Configuration["Cors:WebOrigin"] ?? "http://localhost:8080";
builder.Services.AddCors(options => options.AddPolicy("web-client", policy =>
    policy
        .WithOrigins(webOrigin)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
builder.Services.AddSignalR();
builder.Services.AddHostedService<TripEventNotifier>();

var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.UseCors("web-client");
app.MapHub<TripNotificationHub>("/hubs/trips");
app.Run();
