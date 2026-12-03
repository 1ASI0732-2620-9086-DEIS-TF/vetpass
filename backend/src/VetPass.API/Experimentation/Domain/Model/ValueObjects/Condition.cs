using VetPass.API.Shared.Domain.Exceptions;

namespace VetPass.API.Experimentation.Domain.Model.ValueObjects;

/// <summary>
/// Condition of an experiment a subject is exposed to (section 8.2.4). Every
/// experiment of the product compares two: the current version and the change
/// under test.
/// </summary>
public enum Condition
{
    Control = 1,
    Treatment = 2
}

public static class ConditionExtensions
{
    public const string ControlValue = "control";
    public const string TreatmentValue = "treatment";

    /// <summary>Value with which the condition travels in the API and in the properties of an event.</summary>
    public static string ToValue(this Condition condition) =>
        condition == Condition.Control ? ControlValue : TreatmentValue;

    public static Condition ToCondition(this string? value) => value switch
    {
        ControlValue => Condition.Control,
        TreatmentValue => Condition.Treatment,
        _ => throw new UnknownConditionException(value)
    };
}

public class UnknownConditionException(string? value)
    : InvalidDomainDataException(
        $"La variante '{value}' no existe: las condiciones son '{ConditionExtensions.ControlValue}' " +
        $"y '{ConditionExtensions.TreatmentValue}'.")
{
    public override string Code => "unknown-condition";
}
