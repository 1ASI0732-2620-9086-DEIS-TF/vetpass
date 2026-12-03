using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Services;

namespace VetPass.UnitTests.Experimentation;

/// <summary>Pseudonyms and the draw of the conditions (TS06).</summary>
public class ExperimentTests
{
    private static readonly Experiment Exp01 = ExperimentCatalog.Find(ExperimentCatalog.ActivationInvitation);

    /// <summary>Subjects of a fixed seed: the test gives the same result on every run.</summary>
    private static IEnumerable<Pseudonym> SimulatedOwners(int count)
    {
        var random = new Random(2026);
        var bytes = new byte[16];
        for (var i = 0; i < count; i++)
        {
            random.NextBytes(bytes);
            yield return Pseudonym.ForOwner(new Guid(bytes));
        }
    }

    [Fact]
    public void Pseudonym_IsStableAndDoesNotRevealTheIdentifier()
    {
        var client = Guid.NewGuid();

        var pseudonym = Pseudonym.ForOwner(client);

        pseudonym.ShouldBe(Pseudonym.ForOwner(client));
        pseudonym.Value.Length.ShouldBe(Pseudonym.Length);
        pseudonym.Value.ShouldNotContain(client.ToString("N")[..8]);
        Pseudonym.FromValue(pseudonym.Value).ShouldBe(pseudonym);
    }

    [Fact]
    public void Pseudonym_DependsOnTheKindOfSubject()
    {
        var id = Guid.NewGuid();

        Pseudonym.ForOwner(id).ShouldNotBe(Pseudonym.ForStaff(id));
        Pseudonym.ForStaff(id).ShouldNotBe(Pseudonym.ForVisitor(id));
    }

    [Theory]
    [InlineData("ABCDEF0123456789ABCDEF0123456789")]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Pseudonym_FromAnythingElse_IsRejected(string value) =>
        Should.Throw<InvalidPseudonymException>(() => Pseudonym.FromValue(value));

    [Fact]
    public void Draw_GivesTheSameSubjectTheSameCondition()
    {
        var owner = Pseudonym.ForOwner(Guid.NewGuid());

        Enumerable.Range(0, 20).Select(_ => Exp01.ConditionOf(owner)).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public void Draw_Of1000Subjects_SplitsThemBetween45And55Percent()
    {
        var treatment = SimulatedOwners(1000).Count(owner => Exp01.ConditionOf(owner) == Condition.Treatment);

        treatment.ShouldBeInRange(450, 550);
    }

    [Fact]
    public void Draw_IsIndependentBetweenExperiments()
    {
        var exp02 = ExperimentCatalog.Find(ExperimentCatalog.NextDoseCountdown);

        var same = SimulatedOwners(1000).Count(owner => Exp01.ConditionOf(owner) == exp02.ConditionOf(owner));

        // Si el sorteo no dependiera del experimento, coincidirían los 1 000.
        same.ShouldBeInRange(450, 550);
    }

    [Fact]
    public void Assign_KeepsTheConditionOfTheDraw()
    {
        var owner = Pseudonym.ForOwner(Guid.NewGuid());
        var now = new DateTime(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

        var assignment = Exp01.Assign(owner, now);

        assignment.ExperimentKey.ShouldBe("EXP01");
        assignment.Subject.ShouldBe(owner);
        assignment.Condition.ShouldBe(Exp01.ConditionOf(owner));
        assignment.AssignedAt.ShouldBe(now);
    }

    [Theory]
    [InlineData("EXP04")]
    [InlineData("EXP05")]
    [InlineData("exp01")]
    public void Experiment_NotAssignedByTheApi_IsUnknown(string key) =>
        Should.Throw<UnknownExperimentException>(() => ExperimentCatalog.Find(key));

    [Fact]
    public void Exp02_DoesNotOverlapWithExp01() =>
        ExperimentCatalog.Find("EXP02").ExcludesParticipantsOf.ShouldBe(["EXP01"]);
}
