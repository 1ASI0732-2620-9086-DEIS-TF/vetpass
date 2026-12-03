using System.Text.Json;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Interfaces.REST.Resources;

namespace VetPass.API.Experimentation.Interfaces.REST.Transform;

public static class EventPropertiesFromResourceAssembler
{
    /// <summary>
    /// The properties as plain values. The domain checks their kind; a value
    /// that is neither text, number nor true or false reaches it as text and
    /// is rejected there.
    /// </summary>
    public static IReadOnlyDictionary<string, object?>? ToProperties(RecordEventResource resource) =>
        resource.Properties?.ToDictionary(property => property.Key, property => ToValue(property.Value),
            StringComparer.Ordinal);

    private static object? ToValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText()
    };
}

public static class AssignmentResourceFromEntityAssembler
{
    public static AssignmentResource ToResource(string experimentKey, ExperimentAssignment? assignment) =>
        new(experimentKey, assignment is not null, assignment?.Condition.ToValue());
}
