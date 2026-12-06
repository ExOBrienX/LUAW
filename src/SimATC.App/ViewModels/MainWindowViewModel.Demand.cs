using CommunityToolkit.Mvvm.ComponentModel;

using SimATC.Core.Text;

namespace SimATC.App.ViewModels;

/// <summary>
/// Demanda en vivo del aeropuerto activo (pedido de Marco 2026-12-02): llegadas y salidas programadas para esta hora,
/// cuántas llegadas vienen y cuántas esperan, y lo que aterrizó y despegó en la última hora. Todo con la hora del tráfico y
/// el reloj del motor: a x4 o x8 avanza igual de rápido que el simulador. Se muestra en la tarjeta de pistas y va al log cada
/// 10 minutos de tráfico o cuando la demanda cambia.
/// </summary>
public sealed partial class MainWindowViewModel
{
    [ObservableProperty]
    public partial string DemandText { get; set; } = "";

    private int _demandTick;
    private DateTime _demandLoggedAt;
    private (int Arr, int Dep) _demandLogged = (-1, -1);

    /// <summary>Cada cuánto (de tráfico) va al log, y desde cuánto cambio en la demanda (por hora) se avisa antes.</summary>
    private static readonly TimeSpan DemandLogEvery = TimeSpan.FromMinutes(10);
    private const int DemandLogChange = 3;
    private static readonly TimeSpan DemandLogMinGap = TimeSpan.FromMinutes(5);

#if DEBUG
    private const bool DebugBuild = true;
#else
    private const bool DebugBuild = false;
#endif
    private bool _debugRateWarned;

    /// <summary>
    /// En qué se compiló la app (ADR-213): en Debug el motor cuesta unas 5 veces más (Headless kmia-peak: tick p50 2,9 ms contra
    /// 0,6 en Release), y con el depurador de Visual Studio aún más. Al log al arrancar, para leer bien los cuadros lentos.
    /// </summary>
    private void LogBuild() =>
        Log(Tr.F("Compilación: {0}{1}.", DebugBuild ? "Debug" : "Release", System.Diagnostics.Debugger.IsAttached ? Tr.T(", con el depurador conectado") : ""));

    /// <summary>A x8 o más en Debug, una vez: el motor puede no alcanzar (log de KMIA a x16).</summary>
    private void WarnDebugAtHighRate()
    {
        if (!DebugBuild || _debugRateWarned || (_engine?.SimRate ?? 1) < 8)
            return;
        _debugRateWarned = true;
        Log(Tr.T("Aviso: la app corre en Debug y el simulador va a x8 o más; el motor puede atrasarse. Para probar a esa velocidad, usar Release (dotnet run -c Release)."));
    }

    /// <summary>Desde el refresco de 5 Hz: recalcula una vez por segundo (no en el motor).</summary>
    private void UpdateDemand()
    {
        if (++_demandTick % 5 != 0)
            return;
        WarnDebugAtHighRate();
        if (Airport is not { } ap || _director is not { } d || _engine is not { } e || d.ArrivalRateIcao != ap.Icao)
        {
            DemandText = "";
            return;
        }
        var now = _trafficClock.Now;
        var arr = (int)Math.Round(d.ArrivalRateNow);
        var dep = (int)Math.Round(d.ScheduledDeparturesPerHour(ap.Icao, now) ?? d.ArrivalRateNow);
        var (inbound, holding) = d.Inbound(ap.Icao);
        DemandText = Tr.F("Esta hora: {0} llegadas y {1} salidas programadas · {2} llegadas en camino, {3} en espera · {6} salidas esperando para despegar · última hora: {4} aterrizaron y {5} despegaron",
            arr, dep, inbound, holding, e.LandingsLastHour, e.TakeoffsLastHour, e.DepartureQueue);
        // Un cambio también va al log, pero no más de una vez cada DemandLogMinGap (ADR-213: las salidas del horario suben y
        // bajan de a 3 y escribía cada 7 s a x16).
        var changed = (Math.Abs(arr - _demandLogged.Arr) >= DemandLogChange || Math.Abs(dep - _demandLogged.Dep) >= DemandLogChange)
                      && now - _demandLoggedAt >= DemandLogMinGap;
        if (changed || now - _demandLoggedAt >= DemandLogEvery || now < _demandLoggedAt)
        {
            (_demandLoggedAt, _demandLogged) = (now, (arr, dep));
            Log(Tr.F("{0} ({1:HH:mm} Z): {2}.", ap.Icao, now, DemandText));
        }
    }
}
