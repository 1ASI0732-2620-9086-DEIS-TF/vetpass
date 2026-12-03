using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using VetPass.API.Experimentation.Application.Internal.CommandServices;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.Commands;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Repositories;
using VetPass.API.Experimentation.Domain.Services;
using VetPass.API.Shared.Domain.Services;

namespace VetPass.UnitTests.Experimentation;

/// <summary>Assignment of conditions (TS06) and the events the API records by itself (TS05).</summary>
public class ExperimentationCommandServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Guid Clinic = Guid.NewGuid();

    private readonly InMemoryEvents _events = new();
    private readonly InMemoryAssignments _assignments = new();
    private readonly Schedule _schedule = new();
    private readonly SwitchableUnitOfWork _unitOfWork = new();
    private readonly ExperimentationCommandService _service;

    public ExperimentationCommandServiceTests() =>
        _service = new ExperimentationCommandService(_events, _assignments, _schedule, _unitOfWork,
            new FixedClock(), NullLogger<ExperimentationCommandService>.Instance);

    private Task<ExperimentAssignment?> AssignAsync(string experiment, Pseudonym subject) =>
        _service.AssignConditionAsync(new AssignConditionCommand(experiment, subject), Ct);

    [Fact]
    public async Task Assign_StoresTheConditionAndReturnsItAgain()
    {
        _schedule.Open("EXP01");
        var owner = Pseudonym.ForOwner(Guid.NewGuid());

        var first = await AssignAsync("EXP01", owner);
        var second = await AssignAsync("EXP01", owner);

        first.ShouldNotBeNull();
        second.ShouldBeSameAs(first);
        _assignments.Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Assign_AfterTheExperimentCloses_KeepsTheStoredCondition()
    {
        _schedule.Open("EXP01");
        var owner = Pseudonym.ForOwner(Guid.NewGuid());
        var assigned = await AssignAsync("EXP01", owner);

        _schedule.Close("EXP01");

        (await AssignAsync("EXP01", owner)).ShouldBeSameAs(assigned);
    }

    [Fact]
    public async Task Assign_ExperimentNotAssigning_LeavesTheSubjectOut()
    {
        (await AssignAsync("EXP01", Pseudonym.ForOwner(Guid.NewGuid()))).ShouldBeNull();

        _assignments.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Assign_ParticipantOfExp01WhileItAssigns_DoesNotEnterExp02()
    {
        _schedule.Open("EXP01", "EXP02");
        var owner = Pseudonym.ForOwner(Guid.NewGuid());
        await AssignAsync("EXP01", owner);

        (await AssignAsync("EXP02", owner)).ShouldBeNull();
        (await AssignAsync("EXP02", Pseudonym.ForOwner(Guid.NewGuid()))).ShouldNotBeNull();
    }

    [Fact]
    public async Task Assign_ParticipantOfExp01AfterItCloses_EntersExp02()
    {
        _schedule.Open("EXP01", "EXP02");
        var owner = Pseudonym.ForOwner(Guid.NewGuid());
        await AssignAsync("EXP01", owner);

        _schedule.Close("EXP01");

        (await AssignAsync("EXP02", owner)).ShouldNotBeNull();
    }

    [Fact]
    public async Task OwnerAccessCreated_DrawsExp01AndRecordsItsCondition()
    {
        _schedule.Open("EXP01");
        var client = Guid.NewGuid();

        await _service.RecordOwnerAccessCreatedAsync(client, Clinic, Ct);

        var assignment = _assignments.Items.ShouldHaveSingleItem();
        var created = _events.Items.ShouldHaveSingleItem();
        created.Name.ShouldBe("owner_access_created");
        created.Product.ShouldBe(Product.Api);
        created.Subject.ShouldBe(Pseudonym.ForOwner(client));
        created.ClinicId.ShouldBe(Clinic);
        Property(created, "variant").GetString().ShouldBe(assignment.Condition.ToValue());
    }

    [Fact]
    public async Task OwnerAccessCreated_WithExp01Closed_IsRecordedWithoutVariant()
    {
        await _service.RecordOwnerAccessCreatedAsync(Guid.NewGuid(), Clinic, Ct);

        _events.Items.ShouldHaveSingleItem().Properties.ShouldBe("{}");
    }

    [Fact]
    public async Task OwnerSignedIn_MarksOnlyTheFirstSession()
    {
        var client = Guid.NewGuid();

        await _service.RecordOwnerSignedInAsync(client, Clinic, Ct);
        await _service.RecordOwnerSignedInAsync(client, Clinic, Ct);

        _events.Items.Select(e => Property(e, "firstTime").GetBoolean()).ShouldBe([true, false]);
    }

    [Fact]
    public async Task EventOfTheApi_ThatCannotBeSaved_DoesNotStopTheOperation()
    {
        _unitOfWork.Fails = true;

        await Should.NotThrowAsync(() => _service.RecordOwnerSignedInAsync(Guid.NewGuid(), Clinic, Ct));
    }

    [Fact]
    public async Task EventOfAnApplication_ThatCannotBeSaved_IsReported()
    {
        _unitOfWork.Fails = true;

        await Should.ThrowAsync<InvalidOperationException>(() => _service.RecordEventAsync(
            new RecordEventCommand("app_opened", Product.Mobile, Pseudonym.ForOwner(Guid.NewGuid()), Clinic, null, null),
            Ct));
    }

    private static JsonElement Property(UsageEvent usageEvent, string name) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(usageEvent.Properties)![name];

    private sealed class InMemoryEvents : IUsageEventRepository
    {
        public List<UsageEvent> Items { get; } = [];

        public Task<bool> ExistsAsync(string name, Pseudonym subject, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(e => e.Name == name && e.Subject == subject));

        public Task AddAsync(UsageEvent usageEvent, CancellationToken cancellationToken = default)
        {
            Items.Add(usageEvent);
            return Task.CompletedTask;
        }

        public Task<int> DeleteReceivedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.RemoveAll(e => e.ReceivedAt < cutoff));
    }

    private sealed class InMemoryAssignments : IExperimentAssignmentRepository
    {
        public List<ExperimentAssignment> Items { get; } = [];

        public Task<ExperimentAssignment?> FindAsync(string experimentKey, Pseudonym subject,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(a => a.ExperimentKey == experimentKey && a.Subject == subject));

        public Task AddAsync(ExperimentAssignment assignment, CancellationToken cancellationToken = default)
        {
            Items.Add(assignment);
            return Task.CompletedTask;
        }
    }

    private sealed class Schedule : IExperimentSchedule
    {
        private readonly HashSet<string> _assigning = [];

        public void Open(params string[] keys) => _assigning.UnionWith(keys);

        public void Close(string key) => _assigning.Remove(key);

        public bool IsAssigning(string experimentKey) => _assigning.Contains(experimentKey);
    }

    private sealed class SwitchableUnitOfWork : IUnitOfWork
    {
        public bool Fails { get; set; }

        public Task CompleteAsync(CancellationToken cancellationToken = default) =>
            Fails ? throw new InvalidOperationException("La base no responde.") : Task.CompletedTask;
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);
    }
}
