using VetPass.API.Experimentation.Domain.Model.ValueObjects;

namespace VetPass.API.Experimentation.Domain.Model.Aggregates;

/// <summary>
/// The condition of an experiment a subject was assigned to (TS06). Once
/// stored it does not change, so the person sees the same variant every time
/// (TS06-E1), and it is the record the analysis uses to know who was exposed
/// to what (section 8.4).
/// </summary>
public class ExperimentAssignment
{
    public Guid Id { get; private set; }
    public string ExperimentKey { get; private set; } = null!;
    public Pseudonym Subject { get; private set; } = null!;
    public Condition Condition { get; private set; }
    public DateTime AssignedAt { get; private set; }

    // Required by Entity Framework Core.
    private ExperimentAssignment() { }

    internal ExperimentAssignment(string experimentKey, Pseudonym subject, Condition condition, DateTime assignedAt)
    {
        Id = Guid.NewGuid();
        ExperimentKey = experimentKey;
        Subject = subject;
        Condition = condition;
        AssignedAt = assignedAt;
    }
}
