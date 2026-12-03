using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.Commands;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Repositories;
using VetPass.API.Experimentation.Domain.Services;
using VetPass.API.Shared.Domain.Services;

namespace VetPass.API.Experimentation.Application.Internal.CommandServices;

public class ExperimentationCommandService(
    IUsageEventRepository events,
    IExperimentAssignmentRepository assignments,
    IExperimentSchedule schedule,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<ExperimentationCommandService> logger)
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>Records an event sent by one of the applications (TS05).</summary>
    public async Task RecordEventAsync(RecordEventCommand command, CancellationToken cancellationToken = default)
    {
        var definition = TrackingPlan.Find(command.Name);
        var usageEvent = new UsageEvent(definition, command.Emitter, command.Subject, command.ClinicId,
            command.Properties, command.OccurredAt, Now);

        await events.AddAsync(usageEvent, cancellationToken);
        await unitOfWork.CompleteAsync(cancellationToken);
    }

    /// <summary>Deletes the events older than the retention period (section 8.2.8).</summary>
    public Task<int> PurgeExpiredEventsAsync(CancellationToken cancellationToken = default) =>
        events.DeleteReceivedBeforeAsync(Now - UsageEvent.Retention, cancellationToken);

    /// <summary>
    /// The condition of the subject in the experiment, or none when the subject
    /// does not take part in it (TS06).
    ///
    /// A stored assignment is returned as it is, even after the experiment
    /// stops assigning, so that a person never changes variant (TS06-E1). A
    /// new one is drawn only while the experiment is assigning, and never for
    /// a participant of an experiment it must not overlap with (TS06-E3).
    /// </summary>
    public async Task<ExperimentAssignment?> AssignConditionAsync(AssignConditionCommand command,
        CancellationToken cancellationToken = default)
    {
        var experiment = ExperimentCatalog.Find(command.ExperimentKey);

        var existing = await assignments.FindAsync(experiment.Key, command.Subject, cancellationToken);
        if (existing is not null) return existing;

        if (!schedule.IsAssigning(experiment.Key)) return null;

        foreach (var other in experiment.ExcludesParticipantsOf)
        {
            if (schedule.IsAssigning(other) &&
                await assignments.FindAsync(other, command.Subject, cancellationToken) is not null)
                return null;
        }

        var assignment = experiment.Assign(command.Subject, Now);
        await assignments.AddAsync(assignment, cancellationToken);
        await unitOfWork.CompleteAsync(cancellationToken);
        return assignment;
    }

    /// <summary>
    /// The clinic gave access to the owner of a pet: the owner is drawn into
    /// EXP01 and the event that opens the activation funnel (DBM01) is
    /// recorded with that condition.
    /// </summary>
    public Task RecordOwnerAccessCreatedAsync(Guid clientId, Guid clinicId,
        CancellationToken cancellationToken = default) =>
        TrackAsync(TrackingPlan.OwnerAccessCreated, async () =>
        {
            var subject = Pseudonym.ForOwner(clientId);
            var assignment = await AssignConditionAsync(
                new AssignConditionCommand(ExperimentCatalog.ActivationInvitation, subject), cancellationToken);

            await RecordOwnEventAsync(TrackingPlan.OwnerAccessCreated, subject, clinicId,
                new Dictionary<string, object?> { [TrackingPlan.Variant] = assignment?.Condition.ToValue() },
                cancellationToken);
        });

    /// <summary>An owner opened a session; the first one closes the activation funnel (DBM01).</summary>
    public Task RecordOwnerSignedInAsync(Guid clientId, Guid? clinicId,
        CancellationToken cancellationToken = default) =>
        TrackAsync(TrackingPlan.OwnerSignedIn, async () =>
        {
            var subject = Pseudonym.ForOwner(clientId);
            var firstTime = !await events.ExistsAsync(TrackingPlan.OwnerSignedIn, subject, cancellationToken);

            await RecordOwnEventAsync(TrackingPlan.OwnerSignedIn, subject, clinicId,
                new Dictionary<string, object?> { ["firstTime"] = firstTime }, cancellationToken);
        });

    private Task RecordOwnEventAsync(string name, Pseudonym subject, Guid? clinicId,
        IReadOnlyDictionary<string, object?> properties, CancellationToken cancellationToken) =>
        RecordEventAsync(new RecordEventCommand(name, Product.Api, subject, clinicId, properties, null),
            cancellationToken);

    // La medición acompaña a la operación, pero no puede impedirla: si el
    // evento no se guarda, el dueño igual recibe su acceso o su sesión, y la
    // falla queda en el registro de la API.
    private async Task TrackAsync(string eventName, Func<Task> record)
    {
        try
        {
            await record();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "No se pudo registrar el evento {Event}.", eventName);
        }
    }
}
