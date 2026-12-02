using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Ride.Contracts;

var apiUrl = Environment.GetEnvironmentVariable("RIDE_API_URL") ?? "http://localhost:8080/";
var notificationUrl = Environment.GetEnvironmentVariable("RIDE_NOTIFICATION_URL") ?? "http://localhost:8082/";
using var http = new HttpClient { BaseAddress = new Uri(apiUrl) };
await using var hub = new HubConnectionBuilder()
    .WithUrl(new Uri(new Uri(notificationUrl), "hubs/trips"))
    .WithAutomaticReconnect()
    .Build();

Console.Write("Passenger ID: ");
var passengerId = Console.ReadLine()?.Trim();
if (string.IsNullOrWhiteSpace(passengerId))
{
    Console.Error.WriteLine("Passenger ID is required.");
    return;
}

hub.On<TripStatusChanged>("TripStatusChanged", message =>
{
    Console.WriteLine(
        $"\n[Realtime] Chuyến {message.TripId}: {message.Status}" +
        (message.DriverName is null ? string.Empty : $" - tài xế {message.DriverName}"));
});
hub.Reconnected += async _ => await hub.InvokeAsync("JoinPassenger", passengerId);

while (hub.State == HubConnectionState.Disconnected)
{
    try
    {
        await hub.StartAsync();
    }
    catch (HttpRequestException exception)
    {
        Console.Error.WriteLine($"Không thể kết nối dịch vụ thông báo: {exception.Message}");
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
    catch (TaskCanceledException exception)
    {
        Console.Error.WriteLine($"Kết nối dịch vụ thông báo hết thời gian: {exception.Message}");
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
}
await hub.InvokeAsync("JoinPassenger", passengerId);
Console.WriteLine("Đã kết nối nhận thông báo trạng thái chuyến xe.");

while (true)
{
    Console.WriteLine(
        "\n1. Đặt chuyến\n2. Xem chi tiết chuyến\n3. Lịch sử chuyến\n" +
        "4. Cập nhật trạng thái\n5. Tài xế đang rảnh\n0. Thoát");
    Console.Write("Chọn chức năng: ");
    var choice = Console.ReadLine()?.Trim();

    try
    {
        switch (choice)
        {
            case "1":
                await CreateTripAsync();
                break;
            case "2":
                await GetTripAsync();
                break;
            case "3":
                await GetHistoryAsync();
                break;
            case "4":
                await UpdateStatusAsync();
                break;
            case "5":
                await GetAvailableDriversAsync();
                break;
            case "0":
                return;
            default:
                Console.WriteLine("Lựa chọn không hợp lệ.");
                break;
        }
    }
    catch (HttpRequestException exception)
    {
        Console.Error.WriteLine($"Yêu cầu API thất bại: {exception.Message}");
    }
    catch (TaskCanceledException exception)
    {
        Console.Error.WriteLine($"Yêu cầu API hết thời gian: {exception.Message}");
    }
}

async Task CreateTripAsync()
{
    var pickup = ReadRequired("Điểm đón: ");
    var dropoff = ReadRequired("Điểm đến: ");
    using var response = await http.PostAsJsonAsync(
        "trips",
        new CreateTripRequest(passengerId, pickup, dropoff),
        RideJson.Options);
    await PrintResponseAsync(response);
}

async Task GetTripAsync()
{
    Console.Write("Trip ID: ");
    var id = Console.ReadLine()?.Trim();
    using var response = await http.GetAsync($"trips/{Uri.EscapeDataString(id ?? string.Empty)}");
    await PrintResponseAsync(response);
}

async Task GetHistoryAsync()
{
    using var response = await http.GetAsync($"users/{Uri.EscapeDataString(passengerId)}/trips");
    await PrintResponseAsync(response);
}

async Task UpdateStatusAsync()
{
    Console.Write("Trip ID: ");
    var id = Console.ReadLine()?.Trim();
    Console.Write("Trạng thái mới (InProgress, Completed, Cancelled): ");
    var status = Console.ReadLine()?.Trim();
    using var response = await http.PatchAsJsonAsync(
        $"trips/{Uri.EscapeDataString(id ?? string.Empty)}/status",
        new UpdateTripStatusRequest(status ?? string.Empty),
        RideJson.Options);
    await PrintResponseAsync(response);
}

async Task GetAvailableDriversAsync()
{
    using var response = await http.GetAsync("drivers/available");
    await PrintResponseAsync(response);
}

static string ReadRequired(string prompt)
{
    while (true)
    {
        Console.Write(prompt);
        var value = Console.ReadLine()?.Trim();
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        Console.WriteLine("Giá trị không được để trống.");
    }
}

static async Task PrintResponseAsync(HttpResponseMessage response)
{
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"{(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        return;
    }

    try
    {
        using var document = JsonDocument.Parse(body);
        Console.WriteLine(JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (JsonException)
    {
        Console.WriteLine(body);
    }
}
