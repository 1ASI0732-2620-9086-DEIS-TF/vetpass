using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Swashbuckle.AspNetCore.Annotations;
using VetPass.API.Experimentation.Application.Internal.CommandServices;
using VetPass.API.Experimentation.Domain.Model.Commands;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Services;
using VetPass.API.Experimentation.Interfaces.REST.Resources;
using VetPass.API.Experimentation.Interfaces.REST.Transform;
using VetPass.API.IAM.Domain.Model.ValueObjects;
using VetPass.API.Patients.Application.Internal.QueryServices;
using VetPass.API.Shared.Domain.Exceptions;
using VetPass.API.Shared.Interfaces.ASP.Security;

namespace VetPass.API.Experimentation.Interfaces.REST;

/// <summary>Assignment of the conditions of the experiments (TS06).</summary>
[ApiController]
[Route("api/v1/experiments")]
[Produces(MediaTypeNames.Application.Json)]
[Authorize]
[SwaggerTag("Experimentation — eventos de uso y asignación de variantes")]
public class ExperimentsController(
    ExperimentationCommandService commandService,
    PatientsQueryService patientsQueryService,
    ICurrentUser currentUser) : ControllerBase
{
    /// <summary>
    /// The condition of an experiment for the user who asks or, in an
    /// experiment on owners, for a client of the clinic. It is drawn the first
    /// time and kept afterwards (TS06-E1). <c>participating</c> is false when
    /// the experiment is not assigning or the subject takes part in one it must
    /// not overlap with (TS06-E3): the application then shows the current
    /// version.
    /// </summary>
    [HttpPost("{key}/assignment")]
    [ProducesResponseType(typeof(AssignmentResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Assign(string key,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AssignConditionResource? resource,
        CancellationToken cancellationToken)
    {
        var experiment = ExperimentCatalog.Find(key);
        var subject = experiment.Unit == ExperimentUnit.Staff
            ? StaffSubject()
            : await OwnerSubjectAsync(resource?.ClientId, cancellationToken);

        var assignment = await commandService.AssignConditionAsync(
            new AssignConditionCommand(experiment.Key, subject), cancellationToken);

        return Ok(AssignmentResourceFromEntityAssembler.ToResource(experiment.Key, assignment));
    }

    private Pseudonym StaffSubject() => currentUser.Role == Role.ClinicStaff
        ? Pseudonym.ForStaff(currentUser.Id)
        : throw new ForbiddenOperationException("Este experimento solo incluye al personal de la clínica.");

    // El dueño consulta su propia condición; el personal, la de un cliente de
    // su clínica, que aún puede no tener cuenta (EXP01 se sortea al darle acceso).
    private async Task<Pseudonym> OwnerSubjectAsync(Guid? clientId, CancellationToken cancellationToken)
    {
        if (currentUser.Role == Role.PetOwner)
            return Pseudonym.ForOwner(currentUser.ClientId
                                      ?? throw new ForbiddenOperationException("El dueño no está asociado a ningún cliente."));

        var client = await patientsQueryService.GetClientAsync(
            clientId ?? throw new MissingClientException(), cancellationToken);
        currentUser.EnsureCanAccess(client.ClinicId, client.Id);
        return Pseudonym.ForOwner(client.Id);
    }
}

public class MissingClientException()
    : InvalidDomainDataException("En un experimento sobre dueños, el personal debe indicar el cliente con 'clientId'.")
{
    public override string Code => "missing-client";
}
