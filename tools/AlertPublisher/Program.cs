using System.Text.Json;
using NATS.Client.JetStream;
using NATS.Net;

await using var client = new NatsClient();
var jetStream = client.CreateJetStreamContext();

var alerts = new { deployment_id = "site-a", alert_id = "demo-002"};
byte[] payload = JsonSerializer.SerializeToUtf8Bytes(alerts);

var ack = await jetStream.PublishAsync("alerts.received", payload);
ack.EnsureSuccess();

Console.WriteLine($"Stored in {ack.Stream} at sequence {ack.Seq}");