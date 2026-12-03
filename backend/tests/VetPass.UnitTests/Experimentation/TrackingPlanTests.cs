using System.Text.Json;
using VetPass.API.Experimentation.Domain.Model.Aggregates;
using VetPass.API.Experimentation.Domain.Model.ValueObjects;
using VetPass.API.Experimentation.Domain.Services;

namespace VetPass.UnitTests.Experimentation;

/// <summary>Events of the tracking plan (TS05).</summary>
public class TrackingPlanTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);
    private static readonly Pseudonym Owner = Pseudonym.ForOwner(Guid.NewGuid());

    private static UsageEvent NewEvent(string name, Product emitter, Dictionary<string, object?>? properties = null,
        DateTime? occurredAt = null) =>
        new(TrackingPlan.Find(name), emitter, Owner, Guid.NewGuid(), properties, occurredAt, Now);

    private static Dictionary<string, JsonElement> PropertiesOf(UsageEvent usageEvent) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(usageEvent.Properties)!;

    [Fact]
    public void ValidEvent_KeepsItsDeclaredProperties()
    {
        var saved = NewEvent(TrackingPlan.VisitSaved, Product.Web, new()
        {
            ["durationSeconds"] = 48m,
            ["variant"] = "treatment",
            ["hasPrescription"] = true
        });

        saved.Product.ShouldBe(Product.Web);
        saved.OccurredAt.ShouldBe(Now);
        var properties = PropertiesOf(saved);
        properties["durationSeconds"].GetInt32().ShouldBe(48);
        properties["variant"].GetString().ShouldBe("treatment");
        properties["hasPrescription"].GetBoolean().ShouldBeTrue();
    }

    [Theory]
    [InlineData("checkout_completed")]
    [InlineData("APP_OPENED")]
    [InlineData("")]
    public void UnknownEvent_IsRejected(string name) =>
        Should.Throw<UnknownEventException>(() => TrackingPlan.Find(name));

    [Fact]
    public void UndeclaredProperties_AreDropped()
    {
        var opened = NewEvent(TrackingPlan.CardViewed, Product.Mobile, new()
        {
            ["variant"] = "control",
            ["email"] = "valeria.campos@correo.com",
            ["petName"] = "Kiara"
        });

        PropertiesOf(opened).Keys.ShouldBe(["variant"]);
        opened.Properties.ShouldNotContain("valeria");
    }

    [Fact]
    public void EventWithoutProperties_StoresAnEmptyObject() =>
        NewEvent(TrackingPlan.AppOpened, Product.Mobile).Properties.ShouldBe("{}");

    [Theory]
    [InlineData("variant", "treatment-b")]
    [InlineData("variant", true)]
    [InlineData("hasPrescription", "true")]
    [InlineData("durationSeconds", 12.5)]
    [InlineData("durationSeconds", -1)]
    [InlineData("durationSeconds", 90_000)]
    [InlineData("durationSeconds", "48")]
    public void DeclaredPropertyOfAnotherKind_IsRejected(string property, object value) =>
        Should.Throw<InvalidEventPropertyException>(() =>
            NewEvent(TrackingPlan.VisitSaved, Product.Web, new() { [property] = value }));

    [Theory]
    [InlineData(TrackingPlan.AppOpened, Product.Web)]
    [InlineData(TrackingPlan.VisitSaved, Product.Mobile)]
    [InlineData(TrackingPlan.OwnerSignedIn, Product.Mobile)]
    [InlineData(TrackingPlan.OwnerAccessCreated, Product.Web)]
    [InlineData(TrackingPlan.LandingCtaClicked, Product.Mobile)]
    public void EventOfAnotherProduct_IsRejected(string name, Product emitter) =>
        Should.Throw<EventOfAnotherProductException>(() => NewEvent(name, emitter));

    [Fact]
    public void EventHeldOffline_KeepsTheMomentItHappened()
    {
        var happened = Now.AddDays(-3);

        NewEvent(TrackingPlan.AppOpened, Product.Mobile, occurredAt: happened).OccurredAt.ShouldBe(happened);
    }

    [Theory]
    [InlineData(-8 * 24 * 60)]
    [InlineData(10)]
    public void EventOutOfTime_IsRejected(int minutesFromNow) =>
        Should.Throw<EventOutOfTimeException>(() =>
            NewEvent(TrackingPlan.AppOpened, Product.Mobile, occurredAt: Now.AddMinutes(minutesFromNow)));

    [Fact]
    public void EveryEventOfThePlan_BelongsToOneProduct() =>
        TrackingPlan.All.Select(e => e.Name).ShouldBe(
        [
            "landing_viewed", "landing_cta_clicked", "access_dialog_opened", "owner_access_created", "owner_signed_in",
            "visit_form_opened", "visit_saved", "app_opened", "card_viewed", "history_viewed", "next_dose_answered"
        ], ignoreOrder: true);
}
