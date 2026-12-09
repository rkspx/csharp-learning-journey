using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;
using CaseApi.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace AlertWorker;

public class Worker(
    NatsClient client, 
    IDbContextFactory<CaseDbContext> dbFactory,
    ILogger<Worker> logger) : BackgroundService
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
            "Connected to consumer {Consumer} on stream {Stream}",
            consumer.Info.Name,
            "ALERTS"
        );

        while (!stoppingToken.IsCancellationRequested)
        {
            var delivery = await consumer.NextAsync<byte[]>(
                cancellationToken: stoppingToken
            );

            if (delivery is not {} message)
            {
                logger.LogInformation("no alert arrived before the pull timed out.");            
                continue;
            } 

            
            logger.LogInformation(
                "Received stream sequence {Sequence}, delivery attempt {Attempt}",
                message.Metadata?.Sequence.Stream,
                message.Metadata?.NumDelivered
            );

            if (message.Data is null)
            {
                logger.LogError("Received an empty alert payload.");
                return;
            }   

            AlertMessage? alert;    

            try
            {
                alert = JsonSerializer.Deserialize<AlertMessage>(message.Data);
            }
            catch (JsonException ex)
            {
                logger.LogWarning(
                    ex,
                    "Invalid JSON at stream sequence {Sequence}, delivery attempt {Attempt}",
                    message.Metadata?.Sequence.Stream,
                    message.Metadata?.NumDelivered
                );
                continue;
            }

            if (string.IsNullOrWhiteSpace(alert?.DeploymentId) ||
                string.IsNullOrWhiteSpace(alert.AlertId))
            {
                logger.LogError("Invalid alert payload.");
                return;
            }

            await using var db = await dbFactory.CreateDbContextAsync(stoppingToken);
            await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);

            bool inserted = await TryInsertReceiptAsync(
                db,
                alert.DeploymentId,
                alert.AlertId,
                stoppingToken
            );

            if (inserted)
            {
                db.Cases.Add(new()
                {
                    Title = $"Alert {alert.AlertId} from {alert.DeploymentId}"
                });
                await db.SaveChangesAsync(stoppingToken);
            }
            else
            {
                logger.LogInformation(
                    "Received duplicate alert: {AlertID} on deployment {DeploymentId}",
                    alert.AlertId,
                    alert.DeploymentId
                );
            }

            await transaction.CommitAsync(stoppingToken);

            await message.AckAsync(cancellationToken: stoppingToken);
            logger.LogInformation(
            "Sent acknowledgement from stream sequence {Sequence}",
            message.Metadata?.Sequence.Stream  
            );
        }
    }

    private static async Task<bool> TryInsertReceiptAsync(
        CaseDbContext db,
        string deploymentId,
        string alertId,
        CancellationToken cancellationToken
    )
    {
        int rowsAffected = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO public.alert_receipt (deployment_id, alert_id)
            VALUES ({deploymentId}, {alertId})
            ON CONFLICT (deployment_id, alert_id) DO NOTHING;
            """,
            cancellationToken
        );
        return rowsAffected == 1;
    }
}
