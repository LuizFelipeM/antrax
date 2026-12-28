using System.Diagnostics;

namespace Antrax.Server;

/// <summary>
/// Clock for match phases, the bomb plant, defuse, and secure timers, and the idle timeout.
/// Production runs in real time. Only a Debug build started by the harness
/// may speed these clocks up; arena movement always stays in real time.
/// </summary>
public sealed class ServerClock
{
    public const string PhaseScaleVariable = "ANTRAX_HARNESS_CLOCK_SCALE";
    public const string IdleScaleVariable = "ANTRAX_HARNESS_IDLE_SCALE";
    public const int MaxScale = 60;

    private readonly DateTime _origin = DateTime.UtcNow;
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();

    private ServerClock(int phaseScale, int idleScale)
    {
        PhaseScale = phaseScale;
        IdleScale = idleScale;
    }

    public static ServerClock RealTime { get; } = new(1, 1);

    /// <summary>
    /// Builds a clock for unit tests. Production and the dedicated server still use
    /// <see cref="RealTime"/> or <see cref="FromEnvironment"/>.
    /// </summary>
    internal static ServerClock ForTests(int phaseScale = 1, int idleScale = 1)
    {
        if (phaseScale < 1 || phaseScale > MaxScale)
        {
            throw new ArgumentOutOfRangeException(nameof(phaseScale));
        }

        if (idleScale < 1 || idleScale > MaxScale)
        {
            throw new ArgumentOutOfRangeException(nameof(idleScale));
        }

        return new ServerClock(phaseScale, idleScale);
    }

    public int PhaseScale { get; }

    public int IdleScale { get; }

    public bool IsScaled => PhaseScale != 1 || IdleScale != 1;

    public static ServerClock FromEnvironment()
    {
        var phase = Environment.GetEnvironmentVariable(PhaseScaleVariable);
        var idle = Environment.GetEnvironmentVariable(IdleScaleVariable);
        if (string.IsNullOrWhiteSpace(phase) && string.IsNullOrWhiteSpace(idle))
        {
            return RealTime;
        }

#if DEBUG
        return new ServerClock(Parse(PhaseScaleVariable, phase), Parse(IdleScaleVariable, idle));
#else
        Console.WriteLine("HARNESS_CLOCK_IGNORED release build");
        return RealTime;
#endif
    }

    public DateTime PhaseNow()
    {
        if (PhaseScale == 1)
        {
            return DateTime.UtcNow;
        }

        return _origin + (_elapsed.Elapsed * PhaseScale);
    }

    public TimeSpan IdleTimeout(int seconds)
    {
        return TimeSpan.FromSeconds((double)seconds / IdleScale);
    }

#if DEBUG
    private static int Parse(string name, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 1;
        }

        if (!int.TryParse(raw, out var scale) || scale < 1 || scale > MaxScale)
        {
            throw new InvalidOperationException($"Invalid {name}: {raw}");
        }

        return scale;
    }
#endif
}
