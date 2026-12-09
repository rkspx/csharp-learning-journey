using System.Text.Json.Serialization;

namespace AlertWorker;

public record AlertMessage(
    [property: JsonPropertyName("deployment_id")] string? DeploymentId,
    [property: JsonPropertyName("alert_id")] string? AlertId
);