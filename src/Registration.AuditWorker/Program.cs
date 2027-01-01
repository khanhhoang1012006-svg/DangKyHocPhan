using System.Text;
using System.Text.Json;
using Npgsql;
using RabbitMQ.Client;

var cs = Environment.GetEnvironmentVariable(
    "ConnectionStrings__DefaultConnection")
    ?? throw new Exception("Missing database connection string");

var host = Environment.GetEnvironmentVariable("RabbitMQ__Host")
    ?? "rabbitmq";

var factory = new ConnectionFactory
{
    HostName = host,
    AutomaticRecoveryEnabled = true
};

Console.WriteLine("Audit Worker starting...");

while (true)
{
    try
    {
        await using var db = new NpgsqlConnection(cs);
        await db.OpenAsync();

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true));

        const string exchange = "registration.events";
        const string queue = "registration.audit";

        await channel.ExchangeDeclareAsync(
            exchange, ExchangeType.Fanout, durable: true);

        await channel.QueueDeclareAsync(
            queue, durable: true,
            exclusive: false, autoDelete: false);

        await channel.QueueBindAsync(queue, exchange, "");

        Console.WriteLine("RabbitMQ and PostgreSQL connected.");

        while (true)
        {
            var events = new List<RegistrationEvent>();

            await using (var command = new NpgsqlCommand(
                """
                SELECT event_id, event_type, registration_id,
                       student_id, course_id
                FROM registration_outbox
                WHERE published_at IS NULL
                ORDER BY created_at
                LIMIT 20
                """, db))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    events.Add(new RegistrationEvent(
                        reader.GetGuid(0),
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetInt32(2),
                        reader.GetInt32(3),
                        reader.GetInt32(4)));
                }
            }

            foreach (var evt in events)
            {
                var bytes = Encoding.UTF8.GetBytes(
                    JsonSerializer.Serialize(evt));

                await channel.BasicPublishAsync(
                    exchange: exchange,
                    routingKey: "",
                    mandatory: false,
                    basicProperties: new BasicProperties
                    {
                        Persistent = true,
                        ContentType = "application/json",
                        MessageId = evt.EventId.ToString()
                    },
                    body: bytes);

                await using var mark = new NpgsqlCommand(
                    """
                    UPDATE registration_outbox
                    SET published_at = NOW()
                    WHERE event_id = @id
                    AND published_at IS NULL
                    """, db);

                mark.Parameters.AddWithValue("id", evt.EventId);
                await mark.ExecuteNonQueryAsync();
            }

            for (var i = 0; i < 20; i++)
            {
                var delivery = await channel.BasicGetAsync(queue, false);

                if (delivery is null)
                    break;

                try
                {
                    var evt = JsonSerializer.Deserialize<RegistrationEvent>(
                        delivery.Body.Span)
                        ?? throw new Exception("Invalid event");

                    await using var insert = new NpgsqlCommand(
                        """
                        INSERT INTO registration_audit
                        (event_id, event_type, registration_id,
                         student_id, course_id)
                        VALUES (@id, @type, @reg, @student, @course)
                        ON CONFLICT (event_id) DO NOTHING
                        """, db);

                    insert.Parameters.AddWithValue("id", evt.EventId);
                    insert.Parameters.AddWithValue("type", evt.EventType);
                    insert.Parameters.AddWithValue(
                        "reg",
                        (object?)evt.RegistrationId ?? DBNull.Value);
                    insert.Parameters.AddWithValue("student", evt.StudentId);
                    insert.Parameters.AddWithValue("course", evt.CourseId);

                    await insert.ExecuteNonQueryAsync();
                    await channel.BasicAckAsync(
                        delivery.DeliveryTag, false);

                    Console.WriteLine(
                        $"AUDIT: {evt.EventType} - {evt.EventId}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Audit error: " + ex.Message);
                    await channel.BasicNackAsync(
                        delivery.DeliveryTag, false, true);
                    break;
                }
            }

            await Task.Delay(1000);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("Connection error: " + ex.Message);
        await Task.Delay(5000);
    }
}

public record RegistrationEvent(
    Guid EventId,
    string EventType,
    int? RegistrationId,
    int StudentId,
    int CourseId);
