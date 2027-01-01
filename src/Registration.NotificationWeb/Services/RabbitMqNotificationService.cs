using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using Registration.NotificationWeb.Hubs;

namespace Registration.NotificationWeb.Services;

public class RabbitMqNotificationService : BackgroundService
{
    private readonly IHubContext<CourseHub> _hub;
    private readonly ILogger<RabbitMqNotificationService> _logger;
    private readonly IConfiguration _config;

    public RabbitMqNotificationService(
        IHubContext<CourseHub> hub,
        ILogger<RabbitMqNotificationService> logger,
        IConfiguration config)
    {
        _hub = hub;
        _logger = logger;
        _config = config;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = _config["RabbitMQ:Host"] ?? "localhost",
                    Port = int.TryParse(_config["RabbitMQ:Port"], out var port)
                        ? port : 5673
                };

                await using var connection =
                    await factory.CreateConnectionAsync();

                await using var channel =
                    await connection.CreateChannelAsync();

                const string exchange = "registration.events";
                const string queue = "registration.notifications";

                await channel.ExchangeDeclareAsync(
                    exchange, ExchangeType.Fanout, durable: true);

                await channel.QueueDeclareAsync(
                    queue, durable: true,
                    exclusive: false, autoDelete: false);

                await channel.QueueBindAsync(queue, exchange, "");

                _logger.LogInformation(
                    "Notification Service connected to RabbitMQ.");

                while (!stoppingToken.IsCancellationRequested)
                {
                    var delivery = await channel.BasicGetAsync(queue, false);

                    if (delivery is null)
                    {
                        await Task.Delay(1000, stoppingToken);
                        continue;
                    }

                    try
                    {
                        using var json = JsonDocument.Parse(delivery.Body);

                        var root = json.RootElement;

                        var courseId = root.GetProperty("CourseId").GetInt32();
                        var eventType = root.GetProperty("EventType").GetString();

                        await _hub.Clients.All.SendAsync(
                            "CapacityChanged",
                            new
                            {
                                courseId,
                                eventType,
                                message = "Danh sach hoc phan da thay doi"
                            },
                            stoppingToken);

                        await channel.BasicAckAsync(
                            delivery.DeliveryTag, false);

                        _logger.LogInformation(
                            "SignalR sent: {EventType}, Course {CourseId}",
                            eventType, courseId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Notification processing failed");

                        await channel.BasicNackAsync(
                            delivery.DeliveryTag, false, true);

                        await Task.Delay(1000, stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex, "RabbitMQ unavailable. Retrying...");

                await Task.Delay(5000, stoppingToken);
            }
        }
    }
}
