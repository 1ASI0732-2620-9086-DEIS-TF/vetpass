using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using VetPass.API.Experimentation.Application.Internal.CommandServices;
using VetPass.API.Experimentation.Domain.Model.Commands;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Interfaces.REST.Resources;
using VetPass.API.Experimentation.Interfaces.REST.Transform;
using VetPass.API.IAM.Domain.Model.ValueObjects;
using VetPass.API.Shared.Domain.Exceptions;
using VetPass.API.Shared.Interfaces.ASP.Security;

namespace VetPass.API.Experimentation.Interfaces.REST;

/// <summary>
/// Receives the events of the tracking plan (TS05). They are kept in the
/// database of the platform, so no data of the users is shared with a third
/// party (section 8.2.8).
/// </summary>
[ApiController]
[Route("api/v1/events")]
[Produces(MediaTypeNames.Application.Json)]
[SwaggerTag("Experimentation — eventos de uso y asignación de variantes")]
public class EventsController(ExperimentationCommandService commandService, ICurrentUser currentUser)
    : ControllerBase
{
    private const int MaximumBodyBytes = 4 * 1024;

    /// <summary>
    /// Records an event. The product it comes from is the one of the user who
    /// sends it: the web for the staff, the mobile application for the owner,
    /// and the landing page for a request without session (TS05-E1). Answers
    /// 400 for an event outside the plan (TS05-E2) and drops the properties
    /// the plan does not declare (TS05-E3).
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [RequestSizeLimit(MaximumBodyBytes)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Record([FromBody] RecordEventResource resource,
        CancellationToken cancellationToken)
    {
        var signedIn = User.Identity?.IsAuthenticated == true;

        // Una sesión vencida no convierte al usuario en un visitante anónimo:
        // la aplicación debe renovarla, como en cualquier otro endpoint.
        if (!signedIn && Request.Headers.Authorization.Count > 0) return Unauthorized();

        var (emitter, subject, clinicId) = signedIn ? SignedInSender() : Visitor(resource.VisitorId);

        await commandService.RecordEventAsync(
            new RecordEventCommand(resource.Name, emitter, subject, clinicId,
                EventPropertiesFromResourceAssembler.ToProperties(resource), resource.OccurredAt?.UtcDateTime),
            cancellationToken);

        return Accepted();
    }

    private (Product, Pseudonym, Guid?) SignedInSender() => currentUser.Role switch
    {
        Role.ClinicStaff => (Product.Web, Pseudonym.ForStaff(currentUser.Id), currentUser.ClinicId),
        _ => (Product.Mobile,
            Pseudonym.ForOwner(currentUser.ClientId
                               ?? throw new ForbiddenOperationException("El dueño no está asociado a ningún cliente.")),
            currentUser.ClinicId)
    };

    private static (Product, Pseudonym, Guid?) Visitor(Guid? visitorId) =>
        (Product.Landing, Pseudonym.ForVisitor(visitorId ?? throw new MissingVisitorException()), null);
}

public class MissingVisitorException()
    : InvalidDomainDataException("Un evento sin sesión debe identificar al visitante con 'visitorId'.")
{
    public override string Code => "missing-visitor";
}
