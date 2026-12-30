using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Ride.Contracts.Tests;

public sealed class ApiHealthTests
{
    [Fact]
    public async Task ServiceHealthReportsDatabaseAndUnavailableDependencies()
    {
        using var factory = new HealthApiFactory();
        using var client = factory.CreateClient();

        using var apiResponse = await client.GetAsync("/health");
        Assert.Equal(System.Net.HttpStatusCode.OK, apiResponse.StatusCode);

        using var response = await client.GetAsync("/health/services");
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        var root = document.RootElement;
        Assert.Equal("degraded", root.GetProperty("status").GetString());

        var services = root.GetProperty("services").EnumerateArray()
            .ToDictionary(service => service.GetProperty("name").GetString()!, service => service);
        Assert.Equal(5, services.Count);
        Assert.Equal("healthy", services["Trip Database"].GetProperty("status").GetString());
        Assert.Equal("unreachable", services["Matching Worker"].GetProperty("status").GetString());
        Assert.Equal("unreachable", services["Notification Service"].GetProperty("status").GetString());
        Assert.Equal("unreachable", services["RabbitMQ"].GetProperty("status").GetString());
    }

    private sealed class HealthApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"ride-api-health-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Database"] = $"Data Source={_databasePath}",
                    ["MatchingWorker:BaseUrl"] = "http://127.0.0.1:1/",
                    ["NotificationService:BaseUrl"] = "http://127.0.0.1:1/",
                    ["RabbitMq:ManagementUrl"] = "http://127.0.0.1:1/"
                }));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
            {
                return;
            }

            foreach (var suffix in new[] { "", "-shm", "-wal" })
            {
                var path = _databasePath + suffix;
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
