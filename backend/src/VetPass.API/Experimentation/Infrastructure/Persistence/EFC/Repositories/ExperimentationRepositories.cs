using Microsoft.EntityFrameworkCore;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Repositories;
using VetPass.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using VetPass.API.Shared.Infrastructure.Persistence.EFC.Repositories;

namespace VetPass.API.Experimentation.Infrastructure.Persistence.EFC.Repositories;

public class UsageEventRepository(VetPassDbContext context)
    : BaseRepository<UsageEvent>(context), IUsageEventRepository
{
    public async Task<bool> ExistsAsync(string name, Pseudonym subject,
        CancellationToken cancellationToken = default) =>
        await Context.UsageEvents.AnyAsync(e => e.Name == name && e.Subject == subject, cancellationToken);

    public async Task<int> DeleteReceivedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default) =>
        await Context.UsageEvents.Where(e => e.ReceivedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}

public class ExperimentAssignmentRepository(VetPassDbContext context)
    : BaseRepository<ExperimentAssignment>(context), IExperimentAssignmentRepository
{
    public async Task<ExperimentAssignment?> FindAsync(string experimentKey, Pseudonym subject,
        CancellationToken cancellationToken = default) =>
        await Context.ExperimentAssignments.FirstOrDefaultAsync(
            a => a.ExperimentKey == experimentKey && a.Subject == subject, cancellationToken);
}
