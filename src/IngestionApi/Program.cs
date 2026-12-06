using System.Text.Json;
using Ingestion;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Net;


var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<NatsClient>(_ => new NatsClient());

var app = builder.Build();

app.MapPost("/alerts", async (
    AlertRequest? alert,
    NatsClient client,
    CancellationToken requestAborted) =>
{
    if (string.IsNullOrWhiteSpace(alert?.DeploymentId) ||
        string.IsNullOrWhiteSpace(alert.AlertId))
    {
        return Results.BadRequest(new { error = "deployment_id and alert_id are required"});
    }

    var jetStream = client.CreateJetStreamContext();
    byte[] payload = JsonSerializer.SerializeToUtf8Bytes(alert);

    using var deadline = CancellationTokenSource
        .CreateLinkedTokenSource(requestAborted);
    deadline.CancelAfter(TimeSpan.FromSeconds(5));

    try
    {
        var ack = await jetStream.PublishAsync(
            "alerts.received", payload, cancellationToken: deadline.Token
        );

        ack.EnsureSuccess();
        return Results.Accepted(value: new
        {
            stream = ack.Stream,
            sequence = ack.Seq
        });
    }
    catch (NatsException ex)
    {
        app.Logger.LogError(ex, "Failed to publish alert to JetStream");
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch (OperationCanceledException) when (!requestAborted.IsCancellationRequested)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
        
});

app.MapGet("/", () => "Hello World!");

app.Run();
