using VetPass.API.Experimentation.Domain.Model.ValueObjects;

namespace VetPass.API.Experimentation.Domain.Model.Commands;

/// <summary>An event sent by one of the applications (TS05).</summary>
public record RecordEventCommand(string Name, Product Emitter, Pseudonym Subject, Guid? ClinicId,
    IReadOnlyDictionary<string, object?>? Properties, DateTime? OccurredAt);

/// <summary>The condition of an experiment for a subject, drawn the first time (TS06).</summary>
public record AssignConditionCommand(string ExperimentKey, Pseudonym Subject);
