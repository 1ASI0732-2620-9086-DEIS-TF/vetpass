using System.Security.Cryptography;
using System.Text;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Shared.Domain.Exceptions;

namespace VetPass.API.Experimentation.Domain.Services;

/// <summary>Who is drawn into a condition (unit of assignment, section 8.2.4).</summary>
public enum ExperimentUnit
{
    /// <summary>The owner of a pet, identified by their client.</summary>
    Owner = 1,

    /// <summary>A member of the staff of a clinic.</summary>
    Staff = 2
}

/// <summary>
/// An experiment whose condition the API assigns.
/// </summary>
/// <param name="Key">Identifier of the Experiment Card (section 8.1.5).</param>
/// <param name="Unit">Who is assigned.</param>
/// <param name="ExcludesParticipantsOf">
/// Experiments on the same subject that must not overlap with this one: while
/// any of them is still assigning, its participants do not enter this one
/// (section 8.2.6, TS06-E3).
/// </param>
public sealed record Experiment(string Key, ExperimentUnit Unit, IReadOnlyList<string> ExcludesParticipantsOf)
{
    public ExperimentAssignment Assign(Pseudonym subject, DateTime now) =>
        new(Key, subject, ConditionOf(subject), now);

    /// <summary>
    /// The draw. It is a hash of the experiment and the subject, not a random
    /// number: it splits the subjects in halves without storing any state
    /// (TS06-E2), it gives the same subject the same condition even before the
    /// assignment is stored (TS06-E1), and it gives a subject independent
    /// conditions in different experiments.
    /// </summary>
    public Condition ConditionOf(Pseudonym subject)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Key}:{subject.Value}"));
        return (hash[0] & 1) == 0 ? Condition.Control : Condition.Treatment;
    }
}

/// <summary>
/// The experiments of section 8.2 whose condition the API assigns.
///
/// EXP04 is observational and has no conditions. EXP05 is drawn in the browser
/// of the visitor, as section 8.2.6 decides, because the landing page has no
/// session and must not wait for the API to show its title.
/// </summary>
public static class ExperimentCatalog
{
    public const string ActivationInvitation = "EXP01";
    public const string NextDoseCountdown = "EXP02";
    public const string VisitTemplates = "EXP03";

    private static readonly Dictionary<string, Experiment> Experiments = new Experiment[]
    {
        // La clínica imprime o no la invitación: se sortea al dueño cuando se le da acceso.
        new(ActivationInvitation, ExperimentUnit.Owner, []),
        // Afecta al mismo dueño que EXP01: no se solapa con él mientras EXP01 asigna.
        new(NextDoseCountdown, ExperimentUnit.Owner, [ActivationInvitation]),
        // Intra-sujeto: la asignación fija con qué condición empieza cada miembro
        // del personal; desde ahí alterna una atención con cada condición.
        new(VisitTemplates, ExperimentUnit.Staff, [])
    }.ToDictionary(experiment => experiment.Key, StringComparer.Ordinal);

    public static IEnumerable<Experiment> All => Experiments.Values;

    public static Experiment Find(string? key) =>
        key is not null && Experiments.TryGetValue(key, out var experiment)
            ? experiment
            : throw new UnknownExperimentException(key);
}

/// <summary>
/// Which experiments are assigning subjects now. Opening and closing an
/// experiment is an operational decision, taken when its sample is complete
/// (section 8.2.5), so it is configuration and not code.
/// </summary>
public interface IExperimentSchedule
{
    bool IsAssigning(string experimentKey);
}

/// <summary>The experiment is not in the catalog. Answered with 404.</summary>
public class UnknownExperimentException(string? key)
    : DomainException($"No existe el experimento '{key}' o la API no asigna sus condiciones.")
{
    public override string Code => "unknown-experiment";
}
