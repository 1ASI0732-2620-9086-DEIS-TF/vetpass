using System.Globalization;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Shared.Domain.Exceptions;

namespace VetPass.API.Experimentation.Domain.Services;

/// <summary>Kind of value a property of the tracking plan admits.</summary>
public enum PropertyKind
{
    /// <summary>Condition of an experiment: <c>control</c> or <c>treatment</c>.</summary>
    Variant = 1,

    /// <summary>True or false.</summary>
    Flag = 2,

    /// <summary>Whole number of seconds, from zero to one day.</summary>
    Seconds = 3
}

/// <summary>
/// An event of the tracking plan: the product that emits it and the only
/// properties it may carry.
/// </summary>
public sealed record TrackedEvent(string Name, Product Product, IReadOnlyDictionary<string, PropertyKind> Properties)
{
    private const int MaximumSeconds = 24 * 60 * 60;

    /// <summary>
    /// Keeps the declared properties, checked against their kind, and drops
    /// every other one (TS05-E3). An undeclared property is not an error: it
    /// is what an application could send by mistake, such as an e-mail, and
    /// the safe answer is to discard it without storing it.
    /// </summary>
    public IReadOnlyDictionary<string, object> KeepDeclaredProperties(IReadOnlyDictionary<string, object?>? received)
    {
        var kept = new SortedDictionary<string, object>(StringComparer.Ordinal);
        if (received is null) return kept;

        foreach (var (name, kind) in Properties)
        {
            if (!received.TryGetValue(name, out var value) || value is null) continue;
            kept[name] = Normalize(name, kind, value);
        }

        return kept;
    }

    private object Normalize(string property, PropertyKind kind, object value) => kind switch
    {
        PropertyKind.Variant when value is ConditionExtensions.ControlValue or ConditionExtensions.TreatmentValue => value,
        PropertyKind.Flag when value is bool flag => flag,
        PropertyKind.Seconds when AsWholeSeconds(value) is { } seconds => seconds,
        _ => throw new InvalidEventPropertyException(Name, property, kind)
    };

    private static int? AsWholeSeconds(object value)
    {
        if (value is string or bool) return null;

        decimal number;
        try
        {
            number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is InvalidCastException or FormatException or OverflowException)
        {
            return null;
        }

        return number == decimal.Truncate(number) && number is >= 0 and <= MaximumSeconds ? (int)number : null;
    }
}

/// <summary>
/// The tracking plan of section 8.2.8: the events the product records and
/// nothing else. Collecting an event "just in case" requires adding it here
/// first, together with the metric that justifies it (section 8.2.7).
/// </summary>
public static class TrackingPlan
{
    public const string LandingViewed = "landing_viewed";
    public const string LandingCtaClicked = "landing_cta_clicked";
    public const string AccessDialogOpened = "access_dialog_opened";
    public const string OwnerAccessCreated = "owner_access_created";
    public const string OwnerSignedIn = "owner_signed_in";
    public const string VisitFormOpened = "visit_form_opened";
    public const string VisitSaved = "visit_saved";
    public const string AppOpened = "app_opened";
    public const string CardViewed = "card_viewed";
    public const string HistoryViewed = "history_viewed";
    public const string NextDoseAnswered = "next_dose_answered";

    public const string Variant = "variant";

    private static readonly Dictionary<string, TrackedEvent> Events = new TrackedEvent[]
    {
        // Visitas por variante: el denominador de DBM07 en cada condición de EXP05,
        // que Vercel Web Analytics no distingue.
        new(LandingViewed, Product.Landing, Declare((Variant, PropertyKind.Variant))),
        new(LandingCtaClicked, Product.Landing, Declare((Variant, PropertyKind.Variant))),
        new(AccessDialogOpened, Product.Web, Declare((Variant, PropertyKind.Variant))),
        // La clínica del evento se guarda en su propia columna, no como propiedad.
        new(OwnerAccessCreated, Product.Api, Declare((Variant, PropertyKind.Variant))),
        new(OwnerSignedIn, Product.Api, Declare(("firstTime", PropertyKind.Flag))),
        new(VisitFormOpened, Product.Web, Declare((Variant, PropertyKind.Variant))),
        new(VisitSaved, Product.Web, Declare(
            ("durationSeconds", PropertyKind.Seconds),
            (Variant, PropertyKind.Variant),
            ("hasPrescription", PropertyKind.Flag))),
        new(AppOpened, Product.Mobile, Declare()),
        new(CardViewed, Product.Mobile, Declare((Variant, PropertyKind.Variant))),
        new(HistoryViewed, Product.Mobile, Declare()),
        new(NextDoseAnswered, Product.Mobile, Declare(
            (Variant, PropertyKind.Variant),
            ("correct", PropertyKind.Flag)))
    }.ToDictionary(definition => definition.Name, StringComparer.Ordinal);

    public static IEnumerable<TrackedEvent> All => Events.Values;

    /// <summary>The event with that name, which must be in the plan (TS05-E2).</summary>
    public static TrackedEvent Find(string? name) =>
        name is not null && Events.TryGetValue(name, out var definition)
            ? definition
            : throw new UnknownEventException(name);

    private static Dictionary<string, PropertyKind> Declare(params (string Name, PropertyKind Kind)[] properties) =>
        properties.ToDictionary(property => property.Name, property => property.Kind, StringComparer.Ordinal);
}

public class UnknownEventException(string? name)
    : InvalidDomainDataException($"El evento '{name}' no está en el plan de seguimiento.")
{
    public override string Code => "unknown-event";
}

public class InvalidEventPropertyException(string eventName, string property, PropertyKind kind)
    : InvalidDomainDataException(
        $"La propiedad '{property}' del evento '{eventName}' debe ser {Describe(kind)}.")
{
    public override string Code => "invalid-event-property";

    private static string Describe(PropertyKind kind) => kind switch
    {
        PropertyKind.Variant => "'control' o 'treatment'",
        PropertyKind.Flag => "verdadero o falso",
        _ => "un número entero de segundos entre 0 y 86 400"
    };
}
