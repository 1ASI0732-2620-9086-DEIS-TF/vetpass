using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace VetPass.API.Experimentation.Interfaces.REST.Resources;

/// <summary>An event of the tracking plan (section 8.2.8).</summary>
/// <param name="Name">Name of the event in the tracking plan.</param>
/// <param name="Properties">Its properties; the undeclared ones are dropped.</param>
/// <param name="OccurredAt">When it happened, if the application held it before sending it.</param>
/// <param name="VisitorId">Random identifier kept in the browser; required only from the landing page.</param>
public record RecordEventResource(
    [Required, MaxLength(40)] string Name,
    Dictionary<string, JsonElement>? Properties,
    DateTimeOffset? OccurredAt,
    Guid? VisitorId);

/// <param name="ClientId">The client whose condition the staff asks for, in experiments on owners.</param>
public record AssignConditionResource(Guid? ClientId);

/// <param name="Experiment">Identifier of the experiment.</param>
/// <param name="Participating">Whether the subject takes part in it.</param>
/// <param name="Condition"><c>control</c> or <c>treatment</c>; none when the subject does not take part.</param>
public record AssignmentResource(string Experiment, bool Participating, string? Condition);
