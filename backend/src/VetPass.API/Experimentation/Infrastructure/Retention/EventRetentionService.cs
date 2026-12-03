using VetPass.API.Experimentation.Application.Internal.CommandServices;

namespace VetPass.API.Experimentation.Infrastructure.Retention;

/// <summary>
/// Deletes the usage events older than twelve months (section 8.2.8): when the
/// API starts and then once a day while it runs. In production the API stops
/// when there is no traffic and starts with the next request, so the deletion
/// also runs at least as often as the API is used.
/// </summary>
public class EventRetentionService(IServiceScopeFactory scopes, ILogger<EventRetentionService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await PurgeAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task PurgeAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<ExperimentationCommandService>()
                .PurgeExpiredEventsAsync(stoppingToken);
            if (deleted > 0) logger.LogInformation("Se borraron {Count} eventos de más de 12 meses.", deleted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Una base que no responde no detiene la API: se reintenta al día siguiente.
            logger.LogWarning(exception, "No se pudieron borrar los eventos vencidos.");
        }
    }
}
