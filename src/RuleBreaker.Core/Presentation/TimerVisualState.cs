namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

public sealed record TimerVisualState(
    double RemainingSeconds,
    double TotalSeconds,
    double FractionRemaining,
    ColorRgb BarColor,
    bool IsWarning,
    bool IsCritical,
    bool IsBolder,
    double CompressionFactor,
    double StreamingTensionIntensity)
{
    public static TimerVisualState Capture(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var timer = session.Timer;
        var color = timer.IsCritical
            ? ThemePalette.BrightRed
            : timer.IsWarning
                ? ThemePalette.TimerOrange
                : ThemePalette.Amber;

        var isStreaming = session.EffectivePacingMode == PacingMode.Streaming;
        var compression = TimerTable.CompressionFactor(
            session.EffectivePacingMode, session.StreamingSpeed, session.Config.LevelBaseSeconds)
            * session.TimerPressureFactor;

        var tension = session.StreamingSpeed switch
        {
            StreamingSpeed.Slow => 0.25,
            StreamingSpeed.Medium => 0.50,
            StreamingSpeed.Fast => 0.75,
            StreamingSpeed.Maximum => 1.00,
            _ => 0.0,
        };

        return new TimerVisualState(
            RemainingSeconds: timer.RemainingSeconds,
            TotalSeconds: timer.TotalSeconds,
            FractionRemaining: timer.FractionRemaining,
            BarColor: color,
            IsWarning: timer.IsWarning,
            IsCritical: timer.IsCritical,
            IsBolder: isStreaming || session.TimerPressureActive,
            CompressionFactor: compression,
            StreamingTensionIntensity: tension);
    }
}
