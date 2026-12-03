using VetPass.API.Experimentation.Domain.Services;

namespace VetPass.API.Experimentation.Infrastructure.Configuration;

/// <summary>
/// Reads the experiments that are assigning from the configuration key
/// <c>Experimentation:AssigningExperiments</c>, a list separated by commas
/// (for instance <c>EXP01,EXP03</c>). In a deployment it is set with the
/// environment variable <c>Experimentation__AssigningExperiments</c>, so an
/// experiment opens or closes without a new version.
/// </summary>
public class ConfiguredExperimentSchedule(IConfiguration configuration) : IExperimentSchedule
{
    public const string Key = "Experimentation:AssigningExperiments";

    public bool IsAssigning(string experimentKey) =>
        (configuration[Key] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Contains(experimentKey, StringComparer.Ordinal);
}
