using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Ride.Contracts;

public static class RideRabbitMq
{
    public static ConnectionFactory CreateConnectionFactory(IConfiguration configuration)
    {
        var port = configuration["RabbitMq:Port"];
        return new ConnectionFactory
        {
            HostName = configuration["RabbitMq:HostName"] ?? "localhost",
            Port = port is null ? 5672 : int.Parse(port),
            UserName = configuration["RabbitMq:UserName"] ?? "guest",
            Password = configuration["RabbitMq:Password"] ?? "guest",
            VirtualHost = configuration["RabbitMq:VirtualHost"] ?? "/",
            DispatchConsumersAsync = true
        };
    }
}

public sealed class RabbitMqPublisher(IConfiguration configuration) : IDisposable
{
    private readonly object _gate = new();
    private IConnection? _connection;

    public void PublishToQueue(string queue, string json)
    {
        lock (_gate)
        {
            using var channel = GetConnection().CreateModel();
            channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false);
            Publish(channel, exchange: "", routingKey: queue, json);
        }
    }

    public void PublishEvent(string routingKey, string json)
    {
        lock (_gate)
        {
            using var channel = GetConnection().CreateModel();
            channel.ExchangeDeclare(RideMessaging.TripEventsExchange, ExchangeType.Topic, durable: true);
            foreach (var queue in new[]
                     {
                         RideMessaging.TripApiEventsQueue,
                         RideMessaging.MatchingEventsQueue,
                         RideMessaging.NotificationEventsQueue
                     })
            {
                channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false);
                channel.QueueBind(queue, RideMessaging.TripEventsExchange, RideMessaging.TripStatusRoutingKey);
            }

            Publish(channel, RideMessaging.TripEventsExchange, routingKey, json);
        }
    }

    private IConnection GetConnection()
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        _connection?.Dispose();
        _connection = RideRabbitMq.CreateConnectionFactory(configuration).CreateConnection();
        return _connection;
    }

    private static void Publish(IModel channel, string exchange, string routingKey, string json)
    {
        channel.ConfirmSelect();
        var properties = channel.CreateBasicProperties();
        properties.Persistent = true;
        channel.BasicPublish(
            exchange,
            routingKey,
            properties,
            Encoding.UTF8.GetBytes(json));
        channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _connection?.Dispose();
            _connection = null;
        }
    }
}

public abstract class RabbitMqQueueConsumer<T>(
    IConfiguration configuration,
    ILogger logger,
    string queueName,
    string? exchange = null,
    string? routingKey = null) : BackgroundService
    where T : class
{
    protected abstract Task HandleMessageAsync(T message, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var connection = RideRabbitMq.CreateConnectionFactory(configuration).CreateConnection();
                using var channel = connection.CreateModel();
                channel.QueueDeclare(queueName, durable: true, exclusive: false, autoDelete: false);
                if (exchange is not null)
                {
                    channel.ExchangeDeclare(exchange, ExchangeType.Topic, durable: true);
                    channel.QueueBind(queueName, exchange, routingKey ?? "#");
                }

                logger.LogInformation("Consuming RabbitMQ queue {QueueName}", queueName);
                while (!stoppingToken.IsCancellationRequested && channel.IsOpen)
                {
                    var delivery = channel.BasicGet(queueName, autoAck: false);
                    if (delivery is null)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                        continue;
                    }

                    T? message;
                    try
                    {
                        message = System.Text.Json.JsonSerializer.Deserialize<T>(
                            delivery.Body.Span,
                            RideJson.Options);
                        if (message is null)
                        {
                            throw new System.Text.Json.JsonException("The message body was empty.");
                        }
                    }
                    catch (System.Text.Json.JsonException exception)
                    {
                        logger.LogError(exception, "Discarding invalid message from {QueueName}", queueName);
                        channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: false);
                        continue;
                    }

                    try
                    {
                        await HandleMessageAsync(message, stoppingToken);
                        channel.BasicAck(delivery.DeliveryTag, multiple: false);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: true);
                        break;
                    }
                    catch (Exception exception)
                    {
                        logger.LogError(exception, "Processing failed for queue {QueueName}; retrying", queueName);
                        channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: true);
                        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "RabbitMQ consumer for {QueueName} is unavailable; retrying", queueName);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
