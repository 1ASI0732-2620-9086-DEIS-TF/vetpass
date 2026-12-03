using System.Text.Json;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Services;
using VetPass.API.Shared.Domain.Exceptions;

namespace VetPass.API.Experimentation.Domain.Model.Aggregates;

/// <summary>
/// Something a person did in the product, recorded to compute the metrics of
/// the experiments (TS05). It carries only what section 8.2.8 allows: the
/// pseudonym of the person, the clinic, the moment and the declared
/// properties of the event; never names, e-mails, documents or clinical data.
/// </summary>
public class UsageEvent
{
    /// <summary>
    /// How long an application may hold an event before sending it: the mobile
    /// application keeps them while the phone has no network (US24-E2).
    /// </summary>
    public static readonly TimeSpan MaximumDelay = TimeSpan.FromDays(7);

    /// <summary>How long an event is kept (section 8.2.8): twelve months.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    /// <summary>Difference tolerated between the clock of a device and the one of the API.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public Product Product { get; private set; }
    public Pseudonym Subject { get; private set; } = null!;
    public Guid? ClinicId { get; private set; }

    /// <summary>When the person did it, according to the device that sent it.</summary>
    public DateTime OccurredAt { get; private set; }

    /// <summary>When the API received it.</summary>
    public DateTime ReceivedAt { get; private set; }

    /// <summary>The declared properties, as a JSON object.</summary>
    public string Properties { get; private set; } = null!;

    // Required by Entity Framework Core.
    private UsageEvent() { }

    /// <param name="definition">The event in the tracking plan.</param>
    /// <param name="emitter">The product the request comes from.</param>
    /// <param name="subject">The person the event belongs to.</param>
    /// <param name="clinicId">The clinic of that person, if any.</param>
    /// <param name="properties">The properties as received; the undeclared ones are dropped.</param>
    /// <param name="occurredAt">Moment reported by the device, or none when the event is sent at once.</param>
    /// <param name="now">Current moment, in UTC.</param>
    public UsageEvent(TrackedEvent definition, Product emitter, Pseudonym subject, Guid? clinicId,
        IReadOnlyDictionary<string, object?>? properties, DateTime? occurredAt, DateTime now)
    {
        if (definition.Product != emitter)
            throw new EventOfAnotherProductException(definition.Name, definition.Product);

        var moment = occurredAt ?? now;
        if (moment < now - MaximumDelay || moment > now + ClockTolerance)
            throw new EventOutOfTimeException(definition.Name, moment);

        Id = Guid.NewGuid();
        Name = definition.Name;
        Product = definition.Product;
        Subject = subject;
        ClinicId = clinicId;
        OccurredAt = moment;
        ReceivedAt = now;
        Properties = JsonSerializer.Serialize(definition.KeepDeclaredProperties(properties));
    }
}

/// <summary>
/// A product sent an event that belongs to another one, such as the mobile
/// application sending an event of the web, or any application sending one
/// the API records by itself. Accepting it would let a client distort the
/// metrics of an experiment it does not take part in.
/// </summary>
public class EventOfAnotherProductException(string eventName, Product product)
    : ForbiddenOperationException($"El evento '{eventName}' solo lo registra {Describe(product)}.")
{
    public override string Code => "event-of-another-product";

    private static string Describe(Product product) => product switch
    {
        Product.Landing => "la landing page",
        Product.Web => "la aplicación web de la clínica",
        Product.Mobile => "la aplicación móvil del dueño",
        _ => "la propia API"
    };
}

public class EventOutOfTimeException(string eventName, DateTime occurredAt)
    : InvalidDomainDataException(
        $"El evento '{eventName}' tiene una fecha fuera de rango ({occurredAt:yyyy-MM-dd HH:mm} UTC): " +
        $"se aceptan eventos de los últimos {UsageEvent.MaximumDelay.Days} días.")
{
    public override string Code => "event-out-of-time";
}
