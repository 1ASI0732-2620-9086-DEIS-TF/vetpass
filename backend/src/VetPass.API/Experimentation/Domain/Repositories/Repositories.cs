using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;

namespace VetPass.API.Experimentation.Domain.Repositories;

public interface IUsageEventRepository
{
    /// <summary>Whether the subject already has an event of that name.</summary>
    Task<bool> ExistsAsync(string name, Pseudonym subject, CancellationToken cancellationToken = default);

    Task AddAsync(UsageEvent usageEvent, CancellationToken cancellationToken = default);

    /// <summary>Deletes the events received before the cutoff and returns how many.</summary>
    Task<int> DeleteReceivedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default);
}

public interface IExperimentAssignmentRepository
{
    Task<ExperimentAssignment?> FindAsync(string experimentKey, Pseudonym subject,
        CancellationToken cancellationToken = default);

    Task AddAsync(ExperimentAssignment assignment, CancellationToken cancellationToken = default);
}
