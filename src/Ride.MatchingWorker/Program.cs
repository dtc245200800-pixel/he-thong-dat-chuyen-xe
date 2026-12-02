using Microsoft.EntityFrameworkCore;
using Ride.Contracts;
using Ride.MatchingWorker;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Database") ?? "Data Source=matching.db";
builder.Services.AddDbContext<MatchingDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddHostedService<TripRequestConsumer>();
builder.Services.AddHostedService<TripStatusConsumer>();
builder.Services.AddHostedService<MatchingService>();
builder.Services.AddHostedService<MatchingOutboxPublisher>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
    await db.Database.EnsureCreatedAsync();
    await db.Database.ExecuteSqlRawAsync(
        """
        CREATE TABLE IF NOT EXISTS "CancelledTrips" (
            "TripId" TEXT NOT NULL CONSTRAINT "PK_CancelledTrips" PRIMARY KEY,
            "CancelledAt" INTEGER NOT NULL
        );
        """);
    if (!await db.Drivers.AnyAsync())
    {
        db.Drivers.AddRange(
            new DriverRecord { Id = "driver-001", Name = "Nguyễn An", Vehicle = "Sedan 51A-12345", IsAvailable = true },
            new DriverRecord { Id = "driver-002", Name = "Trần Bình", Vehicle = "SUV 51B-67890", IsAvailable = true },
            new DriverRecord { Id = "driver-003", Name = "Lê Chi", Vehicle = "Sedan 51C-24680", IsAvailable = true });
        await db.SaveChangesAsync();
    }
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapGet("/drivers/available", async (MatchingDbContext db, CancellationToken cancellationToken) =>
{
    var drivers = await db.Drivers
        .Where(driver => driver.IsAvailable)
        .OrderBy(driver => driver.Id)
        .Select(driver => new DriverDto(driver.Id, driver.Name, driver.Vehicle, driver.IsAvailable))
        .ToListAsync(cancellationToken);
    return Results.Ok(drivers);
});

app.Run();
