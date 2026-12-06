using System.Reflection.Metadata;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;
using Npgsql;

namespace AlertWorker;

public class Worker(NatsClient client, ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var jetStream = client.CreateJetStreamContext();
        var config = new ConsumerConfig
        {
          Name = "case-worker",
          DurableName = "case-worker",
          FilterSubject = "alerts.received",
          AckPolicy = ConsumerConfigAckPolicy.Explicit,
          MaxDeliver = 3  
        };

        var consumer = await jetStream.CreateOrUpdateConsumerAsync(
            "ALERTS", config, stoppingToken);

        logger.LogInformation(
            "Connected to consumer {Consumer} on stream {Stram}",
            consumer.Info.Name,
            "ALERTS"
        );

        var delivery = await consumer.NextAsync<byte[]>(
            cancellationToken: stoppingToken
        );

        if (delivery is not {} message)
        {
            logger.LogInformation("no alert arrived before the pull timed out.");            
            return;
        }        

        logger.LogInformation(
            "Received stream sequence {Sequence}, delivery attempt {Attempt}",
            message.Metadata?.Sequence.Stream,
            message.Metadata?.NumDelivered
        );

        await message.AckAsync(cancellationToken: stoppingToken);
        logger.LogInformation(
          "Sent acknowledgement from stream sequence {Sequence}",
          message.Metadata?.Sequence.Stream  
        );
    }

    private static async Task<bool> TryInsertReceiptAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string deploymentId,
        string alertId,
        CancellationToken cancellationToken
    )
    {
        const string sql = """
        INSERT INTO public.alert_receipt (deployment_id, alert_id)
        VALUES ($1, $2)
        ON CONFLICT (deployment_id, alert_id) DO NOTHING
        RETURNING alert_id;
        """;

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(deploymentId);
        command.Parameters.AddWithValue(alertId);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is not null;
    }
}
