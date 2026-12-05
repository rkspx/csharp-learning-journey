using System.Text.Json.Serialization;

namespace Ingestion;

public record AlertRequest(
    [property: JsonPropertyName("deployment_id")] string? DeploymentId,
    [property: JsonPropertyName("alert_id")] string? AlertId
);