using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPass.API.Experimentation.Application.Internal.CommandServices;
using VetPass.API.Experimentation.Domain.Services;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;

namespace VetPass.IntegrationTests;

/// <summary>Usage events (TS05) and assignment of conditions (TS06), with the database.</summary>
public class ExperimentationTests(ApiFixture fixture) : ApiTest(fixture)
{
    private async Task<List<UsageEvent>> EventsAsync(string name)
    {
        var events = new List<UsageEvent>();
        await Api.WithDatabaseAsync(async db =>
            events = await db.UsageEvents.Where(e => e.Name == name).ToListAsync(Ct));
        return events;
    }

    private static async Task<Guid> ClientIdOfAsync(HttpClient staff, string fullName) =>
        (await staff.GetFromJsonAsync<JsonElement>("/api/v1/clients", Ct)).EnumerateArray()
        .First(c => c.GetProperty("fullName").GetString() == fullName).GetProperty("id").GetGuid();

    private static async Task<JsonElement> AssignAsync(HttpClient client, string experiment, Guid? clientId = null)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/experiments/{experiment}/assignment",
            new { clientId }, cancellationToken: Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await JsonAsync(response);
    }

    [Fact]
    public async Task OwnerEvent_IsStoredWithThePseudonymAndWithoutPersonalData()
    {
        var owner = await OwnerAsync();
        var me = await owner.GetFromJsonAsync<JsonElement>("/api/v1/authentication/me", Ct);

        var response = await owner.PostAsJsonAsync("/api/v1/events", new
        {
            name = "card_viewed",
            properties = new { variant = "control", email = "valeria.campos@correo.com" }
        }, cancellationToken: Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var viewed = (await EventsAsync("card_viewed")).ShouldHaveSingleItem();
        viewed.Product.ShouldBe(Product.Mobile);
        viewed.Subject.ShouldBe(Pseudonym.ForOwner(me.GetProperty("clientId").GetGuid()));
        viewed.ClinicId.ShouldBe(me.GetProperty("clinicId").GetGuid());
        viewed.Properties.ShouldNotContain("valeria");
        JsonElement.Parse(viewed.Properties).GetProperty("variant").GetString().ShouldBe("control");
    }

    [Fact]
    public async Task UnknownEvent_IsRejectedAndNotStored()
    {
        var response = await (await StaffAsync()).PostAsJsonAsync("/api/v1/events",
            new { name = "patient_exported" }, cancellationToken: Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonAsync(response)).GetProperty("code").GetString().ShouldBe("unknown-event");
        (await EventsAsync("patient_exported")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("staff", "card_viewed")]
    [InlineData("owner", "visit_saved")]
    [InlineData("owner", "owner_signed_in")]
    public async Task EventOfAnotherProduct_IsForbidden(string sender, string name)
    {
        var client = sender == "staff" ? await StaffAsync() : await OwnerAsync();

        var response = await client.PostAsJsonAsync("/api/v1/events", new { name }, cancellationToken: Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task LandingVisitor_IsIdentifiedByTheBrowserAndNotByASession()
    {
        var visitor = Guid.NewGuid();
        var anonymous = Api.CreateClient();

        var withVisitor = await anonymous.PostAsJsonAsync("/api/v1/events",
            new { name = "landing_cta_clicked", visitorId = visitor, properties = new { variant = "treatment" } },
            cancellationToken: Ct);
        var withoutVisitor = await anonymous.PostAsJsonAsync("/api/v1/events",
            new { name = "landing_cta_clicked" }, cancellationToken: Ct);
        var webEvent = await anonymous.PostAsJsonAsync("/api/v1/events",
            new { name = "visit_saved", visitorId = visitor }, cancellationToken: Ct);

        withVisitor.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        withoutVisitor.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        webEvent.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var clicked = (await EventsAsync("landing_cta_clicked")).ShouldHaveSingleItem();
        clicked.Subject.ShouldBe(Pseudonym.ForVisitor(visitor));
        clicked.ClinicId.ShouldBeNull();
    }

    [Fact]
    public async Task InvalidSession_IsUnauthorizedInsteadOfAnonymous()
    {
        var client = Api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FakeIdentityProvider.ForgedToken());

        var response = await client.PostAsJsonAsync("/api/v1/events",
            new { name = "landing_cta_clicked", visitorId = Guid.NewGuid() }, cancellationToken: Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task OwnerAccess_RecordsTheActivationFunnelOfExp01()
    {
        var staff = await StaffAsync();
        var jorge = await ClientIdOfAsync(staff, "Jorge Aliaga");

        // El diálogo «Dar acceso» pide la condición antes de crear la cuenta.
        var assigned = await AssignAsync(staff, "EXP01", jorge);
        (await AssignAsync(staff, "EXP01", jorge)).GetProperty("condition").GetString()
            .ShouldBe(assigned.GetProperty("condition").GetString());

        var created = await JsonAsync(await staff.PostAsJsonAsync("/api/v1/authentication/owner-accounts",
            new { email = "jorge.aliaga@correo.com", fullName = "Jorge Aliaga", clientId = jorge }, cancellationToken: Ct));
        var temporary = created.GetProperty("temporaryPassword").GetString()!;
        await Api.SignInAsync("jorge.aliaga@correo.com", temporary);
        await Api.SignInAsync("jorge.aliaga@correo.com", temporary);

        var access = (await EventsAsync("owner_access_created")).ShouldHaveSingleItem();
        access.Subject.ShouldBe(Pseudonym.ForOwner(jorge));
        JsonElement.Parse(access.Properties).GetProperty("variant").GetString()
            .ShouldBe(assigned.GetProperty("condition").GetString());

        var signIns = (await EventsAsync("owner_signed_in")).Where(e => e.Subject == Pseudonym.ForOwner(jorge));
        // El reloj de la prueba está detenido: el orden lo verifica la prueba unitaria.
        signIns.Select(e => JsonElement.Parse(e.Properties).GetProperty("firstTime").GetBoolean())
            .ShouldBe([true, false], ignoreOrder: true);
    }

    [Fact]
    public async Task OwnerOfExp01_DoesNotEnterExp02WhileExp01Assigns()
    {
        var staff = await StaffAsync();
        var valeria = await ClientIdOfAsync(staff, "Valeria Campos");
        await AssignAsync(staff, "EXP01", valeria);

        var exp02 = await AssignAsync(await OwnerAsync(), "EXP02");

        exp02.GetProperty("participating").GetBoolean().ShouldBeFalse();
        exp02.GetProperty("condition").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task StaffExperiment_AssignsTheStaffAndOnlyThem()
    {
        var staff = await AssignAsync(await StaffAsync(), "EXP03");
        var owner = await (await OwnerAsync()).PostAsJsonAsync("/api/v1/experiments/EXP03/assignment",
            new { }, cancellationToken: Ct);

        staff.GetProperty("participating").GetBoolean().ShouldBeTrue();
        staff.GetProperty("condition").GetString().ShouldBeOneOf("control", "treatment");
        owner.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var stored = 0;
        await Api.WithDatabaseAsync(async db => stored = await db.ExperimentAssignments.CountAsync(Ct));
        stored.ShouldBe(1);
    }

    [Fact]
    public async Task EventsOlderThanTwelveMonths_AreDeleted()
    {
        var owner = Pseudonym.ForOwner(Guid.NewGuid());
        var now = VetPassApiFactory.Now.UtcDateTime;
        await Api.WithDatabaseAsync(async db =>
        {
            db.UsageEvents.Add(new UsageEvent(TrackingPlan.Find("app_opened"), Product.Mobile, owner, null, null,
                null, now.AddDays(-366)));
            db.UsageEvents.Add(new UsageEvent(TrackingPlan.Find("app_opened"), Product.Mobile, owner, null, null,
                null, now.AddDays(-300)));
            await db.SaveChangesAsync(Ct);
        });

        using var scope = Api.Services.CreateScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<ExperimentationCommandService>()
            .PurgeExpiredEventsAsync(Ct);

        deleted.ShouldBe(1);
        (await EventsAsync("app_opened")).ShouldHaveSingleItem().ReceivedAt.ShouldBe(now.AddDays(-300));
    }

    [Fact]
    public async Task Assignment_OfAnUnknownExperimentOrWithoutClient_IsRejected()
    {
        var staff = await StaffAsync();

        (await staff.PostAsJsonAsync("/api/v1/experiments/EXP09/assignment", new { }, cancellationToken: Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var withoutClient = await staff.PostAsJsonAsync("/api/v1/experiments/EXP01/assignment", new { },
            cancellationToken: Ct);
        withoutClient.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonAsync(withoutClient)).GetProperty("code").GetString().ShouldBe("missing-client");
    }
}
