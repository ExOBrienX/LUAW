namespace SimATC.Core.Traffic;

/// <summary>
/// Hora con la que se programa el tráfico (ADR-194). Por defecto es la UTC del PC, como siempre. En modo experimental
/// sigue la hora del simulador (<c>ABSOLUTE TIME</c>, V-20): avanza con el simrate entre muestras, se detiene en pausa y
/// avisa los saltos (cambio de hora en el simulador o de modo) para que el director corra sus horarios.
/// Thread-safe: el avance llega por el hilo de SimConnect, las muestras por la UI y la lectura desde el director.
/// </summary>
public sealed class TrafficClock(Func<DateTime>? realUtc = null)
{
    /// <summary>Diferencia que cuenta como salto de hora (y no como la corrección normal de cada muestra).</summary>
    public const double JumpSeconds = 600;

    private readonly Func<DateTime> _realUtc = realUtc ?? (() => DateTime.UtcNow);
    private readonly Lock _lock = new();
    private DateTime _sim;
    private bool _synced;
    private bool _experimental;
    private TimeSpan _pendingJump;

    /// <summary>Usar la hora del simulador (experimental). Cambiarlo cuenta como salto si las horas difieren.</summary>
    public bool UseSimulatorTime
    {
        get { lock (_lock) return _experimental; }
        set
        {
            lock (_lock)
            {
                if (value == _experimental)
                    return;
                var before = NowLocked();
                _experimental = value;
                NoteJump(NowLocked() - before);
            }
        }
    }

    /// <summary>Si ya llegó una hora válida del simulador.</summary>
    public bool HasSimulatorTime
    {
        get { lock (_lock) return _synced; }
    }

    /// <summary>La hora del tráfico (UTC).</summary>
    public DateTime Now
    {
        get { lock (_lock) return NowLocked(); }
    }

    /// <summary>Avance entre muestras: tiempo real del cuadro × simrate; nada en pausa.</summary>
    public void Advance(double realSeconds, double simRate, bool paused)
    {
        if (paused || realSeconds <= 0 || simRate <= 0)
            return;
        lock (_lock)
        {
            if (_synced)
                _sim = _sim.AddSeconds(realSeconds * simRate);
        }
    }

    /// <summary>Muestra de la hora del simulador: manda sobre el avance estimado.</summary>
    public void Sync(DateTime simUtc)
    {
        lock (_lock)
        {
            var before = NowLocked();
            _sim = DateTime.SpecifyKind(simUtc, DateTimeKind.Utc);
            _synced = true;
            NoteJump(NowLocked() - before);
        }
    }

    /// <summary>El salto pendiente (cero si no hubo) y lo olvida: quien lo toma corre los horarios en esa diferencia.</summary>
    public TimeSpan TakeJump()
    {
        lock (_lock)
        {
            var j = _pendingJump;
            _pendingJump = TimeSpan.Zero;
            // Saltos que se anulan (encender y apagar la opción antes de que el director los tome): lo que queda no es salto.
            return Math.Abs(j.TotalSeconds) > JumpSeconds ? j : TimeSpan.Zero;
        }
    }

    private DateTime NowLocked() => _experimental && _synced ? _sim : _realUtc();

    private void NoteJump(TimeSpan delta)
    {
        if (Math.Abs(delta.TotalSeconds) > JumpSeconds)
            _pendingJump += delta;
    }
}
