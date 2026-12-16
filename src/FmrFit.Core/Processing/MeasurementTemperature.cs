using FmrFit.Core.IO;

namespace FmrFit.Core.Processing;

/// <summary>Summary of the sample temperature logged with a measurement.</summary>
public static class MeasurementTemperature
{
    /// <summary>
    /// Mean, first and last temperature of the kept data rows, and the setpoint of the first row; null if the
    /// measurement has no temperature column or no rows. The setpoint is null without a setpoint column.
    /// </summary>
    public static WorkFileTemperature? Summarize(FmrMeasurement measurement)
    {
        if (measurement.TemperatureC is not { Length: > 0 } t)
            return null;
        double? setpoint = measurement.TemperatureSetpointC is { Length: > 0 } s ? s[0] : null;
        return new WorkFileTemperature(t.Average(), t[0], t[^1], setpoint);
    }
}
