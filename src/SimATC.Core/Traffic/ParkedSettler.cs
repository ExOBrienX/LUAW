using SimATC.Core.Engine;
using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Core.Text;
using SimATC.Core.Units;

namespace SimATC.Core.Traffic;

/// <summary>
/// Vuelve a apoyar en el suelo a los estacionados que quedaron flotando (ADR-232, reporte en Barajas: ~3 m). El destino se
/// llena a 150 NM, cuando el simulador todavía no tiene el terreno fino de ahí; al que ya está quieto nadie le vuelve a
/// escribir la posición. Con el piloto cerca se mira la altura de cada uno cada cierto tiempo y solo se corrige al que está
/// alto. Corre en el hilo del puente; pocas lecturas por cuadro.
/// </summary>
public sealed class ParkedSettler
{
    /// <summary>Cada cuánto se revisan todos (s reales).</summary>
    public const double RoundS = 15;

    /// <summary>Se revisa con el piloto a menos de esto (m): ahí el simulador ya carga el terreno fino.</summary>
    public const double NearM = 10 * UnitConversions.MetersPerNauticalMile;

    /// <summary>Más alto que su altura normal en tierra por esto (ft) = flotando. APROXIMADO (las alturas son por categoría).</summary>
    public const double ExtraFt = 6;

    /// <summary>Intentos por avión.</summary>
    public const int MaxTries = 4;

    private const int RequestsPerFrame = 4;

    private sealed class Entry(InjectedParked item)
    {
        public InjectedParked Item = item;
        public double AllowedFt = AircraftPerformance.For(item.Aircraft.Match.Model).ReferenceAglFt + ExtraFt;
        public int Tries;
        /// <summary>AGL que tenía al corregirlo; NaN si no se está esperando el resultado.</summary>
        public double FromFt = double.NaN;
    }

    private readonly ISimBridge _bridge;
    private readonly ParkedTraffic _parked;
    private readonly Action<string> _log;
    private Dictionary<uint, Entry> _entries = [];
    private IReadOnlyList<InjectedParked> _round = [];
    private int _next;
    private double _timer = RoundS;
    private GeoPoint _user;
    private bool _hasUser;
    private int _fixed, _stuck;
    private double _maxFt;

    public ParkedSettler(ISimBridge bridge, ParkedTraffic parked, Action<string> log)
    {
        _bridge = bridge;
        _parked = parked;
        _log = log;
        bridge.UserStateUpdated += s => (_user, _hasUser) = (s.Position, true);
        bridge.Frame += OnFrame;
        bridge.ObjectAltitude += OnAltitude;
    }

    private void OnFrame(FrameInfo frame)
    {
        if (frame.Paused || !_hasUser)
            return;
        _timer += frame.RealSeconds;
        if (_timer >= RoundS)
        {
            _timer = 0;
            StartRound();
        }
        for (var sent = 0; _next < _round.Count && sent < RequestsPerFrame; _next++)
        {
            if (GeoMath.DistanceM(_round[_next].Position, _user) > NearM)
                continue;
            _bridge.RequestAltitude(_round[_next].ObjectId);
            sent++;
        }
    }

    private void StartRound()
    {
        if (_fixed > 0)
            _log(Tr.F("{0} aviones estacionados flotaban (hasta {1:0.0} m): se vuelven a apoyar en el suelo.", _fixed,
                _maxFt * UnitConversions.MetersPerFoot));
        if (_stuck > 0)
            _log(Tr.F("{0} aviones estacionados siguen a la misma altura después de apoyarlos (hasta {1:0.0} m sobre el terreno).", _stuck,
                _maxFt * UnitConversions.MetersPerFoot));
        (_fixed, _stuck, _maxFt) = (0, 0, 0);
        _round = _parked.Snapshot();
        _next = 0;
        var entries = new Dictionary<uint, Entry>(_round.Count);
        foreach (var item in _round)
        {
            var e = _entries.GetValueOrDefault(item.ObjectId) ?? new Entry(item);
            e.Item = item;
            entries[item.ObjectId] = e;
        }
        _entries = entries;
    }

    private void OnAltitude(uint id, double altitudeFt, double aglFt)
    {
        if (!_entries.TryGetValue(id, out var e))
            return; // de los que mueve el motor
        if (!double.IsNaN(e.FromFt) && Math.Abs(aglFt - e.FromFt) < 1)
        {
            // Escribirle la posición no lo movió: es su altura normal (o el simulador no lo baja). No se insiste.
            e.AllowedFt = aglFt + ExtraFt;
            _stuck++;
            _maxFt = Math.Max(_maxFt, aglFt);
        }
        e.FromFt = double.NaN;
        if (aglFt <= e.AllowedFt || e.Tries >= MaxTries || !_parked.Contains(id))
            return;
        e.Tries++;
        e.FromFt = aglFt;
        var normalFt = e.AllowedFt - ExtraFt;
        _fixed++;
        _maxFt = Math.Max(_maxFt, aglFt - normalFt);
        // En tierra el simulador lo apoya solo (ADR-017); la altura es la del suelo que informa más la normal del avión.
        _bridge.SetPose(id, new AircraftPose(e.Item.Position, altitudeFt - aglFt + normalFt, e.Item.HeadingDeg, 0, 0, OnGround: true, AirspeedKt: 0));
    }
}
