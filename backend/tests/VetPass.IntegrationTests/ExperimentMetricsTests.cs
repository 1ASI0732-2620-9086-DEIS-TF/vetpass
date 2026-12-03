using Npgsql;

namespace VetPass.IntegrationTests;

/// <summary>
/// The queries of docs/metricas-experimentos.sql, run against known data. They
/// are the ones the team pastes in the SQL Editor of Supabase to analyse the
/// experiments (section 8.4), so a change of the schema that breaks them must
/// stop the pipeline.
/// </summary>
public class ExperimentMetricsTests(ApiFixture fixture) : ApiTest(fixture)
{
    private const string DemoClinic = "33333333-3333-4333-8333-000000000001";
    private static readonly Guid OtherClinic = Guid.Parse("44444444-4444-4444-8444-000000000001");

    // El período de prueba reemplaza al de las consultas: desde el 1 de enero
    // hasta el 1 de junio de 2026.
    private static readonly DateTime From = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Until = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly Dictionary<string, string> Queries = LoadQueries();

    private static Dictionary<string, string> LoadQueries()
    {
        var file = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "metricas-experimentos.sql"));
        return file.Split("-- @metrica ", StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .ToDictionary(block => block[..block.IndexOf('\n', StringComparison.Ordinal)].Trim(),
                block => block[(block.IndexOf('\n', StringComparison.Ordinal) + 1)..]
                    .Replace("timestamptz '2026-12-03'", "timestamptz '2026-01-01'", StringComparison.Ordinal)
                    .Replace("now()", "timestamptz '2026-06-01'", StringComparison.Ordinal));
    }

    private static string Subject() => Guid.NewGuid().ToString("N");

    private async Task<List<Dictionary<string, object?>>> RunAsync(string metric)
    {
        await using var connection = new NpgsqlConnection(Api.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(Queries[metric], connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);

        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount)
                .ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
        }
        return rows;
    }

    private async Task EventAsync(string name, string subject, DateTime occurredAt, Guid? clinic = null,
        string properties = "{}")
    {
        await using var connection = new NpgsqlConnection(Api.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO vetpass.usage_events (id, name, product, subject, clinic_id, occurred_at, received_at, properties)
            VALUES (@id, @name, 'Api', @subject, @clinic, @at, @at, @properties::jsonb)
            """, connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("subject", subject);
        command.Parameters.AddWithValue("clinic", (object?)clinic ?? DBNull.Value);
        command.Parameters.AddWithValue("at", occurredAt);
        command.Parameters.AddWithValue("properties", properties);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task AssignAsync(string experiment, string subject, string condition)
    {
        await using var connection = new NpgsqlConnection(Api.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO vetpass.experiment_assignments (id, experiment_key, subject, condition, assigned_at)
            VALUES (@id, @experiment, @subject, @condition, @at)
            """, connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("experiment", experiment);
        command.Parameters.AddWithValue("subject", subject);
        command.Parameters.AddWithValue("condition", condition);
        command.Parameters.AddWithValue("at", From);
        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>An owner who gets access on <paramref name="day"/> and signs in <paramref name="signsInAfterDays"/> later.</summary>
    private async Task OwnerAsync(string condition, int day, int? signsInAfterDays, Guid? clinic = null)
    {
        var owner = Subject();
        var created = From.AddDays(day);
        await AssignAsync("EXP01", owner, condition);
        await EventAsync("owner_access_created", owner, created, clinic ?? OtherClinic,
            $$"""{"variant": "{{condition.ToLowerInvariant()}}"}""");
        if (signsInAfterDays is { } after)
            await EventAsync("owner_signed_in", owner, created.AddDays(after), clinic ?? OtherClinic, """{"firstTime": true}""");
    }

    [Fact]
    public void EveryMetricOfTheDesign_HasItsQuery() =>
        Queries.Keys.ShouldBe(["DBM01", "DBM02", "DBM03", "DBM04", "DBM05", "DBM06", "DBM07", "DBM08",
            "DBM09_DBM11", "DBM10", "DBM12", "EXP04", "BALANCE"], ignoreOrder: true);

    [Fact]
    public async Task Dbm01_CountsActivationsWithinThirtyDaysByCondition()
    {
        await OwnerAsync("Control", day: 10, signsInAfterDays: 5);
        await OwnerAsync("Control", day: 11, signsInAfterDays: null);
        await OwnerAsync("Treatment", day: 12, signsInAfterDays: 1);
        await OwnerAsync("Treatment", day: 13, signsInAfterDays: 40);
        // Fuera del análisis: la clínica de demostración y un acceso sin 30 días cumplidos.
        await OwnerAsync("Treatment", day: 14, signsInAfterDays: 1, clinic: Guid.Parse(DemoClinic));
        await OwnerAsync("Control", day: 140, signsInAfterDays: 1);

        var result = (await RunAsync("DBM01")).ShouldHaveSingleItem();

        Convert.ToInt32(result["duenos_control"]).ShouldBe(2);
        Convert.ToInt32(result["activados_control"]).ShouldBe(1);
        Convert.ToInt32(result["duenos_experimental"]).ShouldBe(2);
        Convert.ToInt32(result["activados_experimental"]).ShouldBe(1);
        Convert.ToDecimal(result["z"]).ShouldBe(0m);
    }

    [Fact]
    public async Task Dbm05_PairsTheRegistrationsOfEachParticipant()
    {
        var first = Subject();
        var second = Subject();
        var at = From.AddDays(20);
        foreach (var (subject, variant, seconds, minute) in new[]
                 {
                     (first, "control", 80, 0), (first, "treatment", 50, 1), (first, "control", 70, 2),
                     (first, "treatment", 55, 3), (second, "treatment", 40, 0), (second, "control", 60, 1),
                 })
        {
            await EventAsync("visit_saved", subject, at.AddMinutes(minute), OtherClinic,
                $$"""{"variant": "{{variant}}", "durationSeconds": {{seconds}}, "hasPrescription": false}""");
        }

        var result = (await RunAsync("DBM05")).ShouldHaveSingleItem();

        Convert.ToInt32(result["pares"]).ShouldBe(3);
        Convert.ToDouble(result["mediana_control"]).ShouldBe(70);
        Convert.ToDouble(result["mediana_experimental"]).ShouldBe(50);
        Convert.ToDecimal(result["diferencia_media"]).ShouldBe(-21.67m);
    }

    [Fact]
    public async Task Dbm06_And_Dbm07_CompareTheProportionsOfEachCondition()
    {
        var at = From.AddDays(30);
        foreach (var (variant, correct) in new[] { ("control", true), ("control", false), ("treatment", true), ("treatment", true) })
            await EventAsync("next_dose_answered", Subject(), at, OtherClinic,
                $$"""{"variant": "{{variant}}", "correct": {{(correct ? "true" : "false")}}}""");

        foreach (var (variant, clicks) in new[] { ("control", true), ("control", false), ("treatment", false), ("treatment", true), ("treatment", false) })
        {
            var visitor = Subject();
            await EventAsync("landing_viewed", visitor, at, properties: $$"""{"variant": "{{variant}}"}""");
            if (clicks) await EventAsync("landing_cta_clicked", visitor, at.AddMinutes(1), properties: $$"""{"variant": "{{variant}}"}""");
        }

        var answers = (await RunAsync("DBM06")).ShouldHaveSingleItem();
        Convert.ToDecimal(answers["tasa_control"]).ShouldBe(0.5m);
        Convert.ToDecimal(answers["tasa_experimental"]).ShouldBe(1m);

        var clicksByCondition = (await RunAsync("DBM07")).ShouldHaveSingleItem();
        Convert.ToInt32(clicksByCondition["visitantes_control"]).ShouldBe(2);
        Convert.ToInt32(clicksByCondition["clics_control"]).ShouldBe(1);
        Convert.ToInt32(clicksByCondition["visitantes_experimental"]).ShouldBe(3);
        Convert.ToInt32(clicksByCondition["clics_experimental"]).ShouldBe(1);
    }

    [Fact]
    public async Task ClinicalMetrics_LeaveOutTheDemonstrationClinic()
    {
        // El caso de demostración tiene dosis y atenciones, todas de la clínica excluida.
        Convert.ToInt32((await RunAsync("DBM02")).ShouldHaveSingleItem()["cartillas_activas"]).ShouldBe(0);
        Convert.ToInt32((await RunAsync("DBM03")).ShouldHaveSingleItem()["clinicas_activas"]).ShouldBe(0);
        Convert.ToInt32((await RunAsync("DBM12")).ShouldHaveSingleItem()["atenciones"]).ShouldBe(0);
    }

    [Theory]
    [InlineData("DBM04")]
    [InlineData("DBM08")]
    [InlineData("DBM09_DBM11")]
    [InlineData("DBM10")]
    [InlineData("EXP04")]
    [InlineData("BALANCE")]
    public async Task EveryOtherQuery_RunsOnTheCurrentSchema(string metric)
    {
        await OwnerAsync("Treatment", day: 10, signsInAfterDays: 1);

        await Should.NotThrowAsync(() => RunAsync(metric));
    }
}
