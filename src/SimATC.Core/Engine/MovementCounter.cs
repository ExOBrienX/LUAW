namespace SimATC.Core.Engine;

/// <summary>
/// Cuenta movimientos (aterrizajes o despegues) en una ventana de tiempo simulado, sin asignar memoria: un búfer circular
/// de instantes. Se escribe y se cuenta en el hilo del motor; con más movimientos que el búfer en la ventana, cuenta el
/// tope (256 por hora es más que cualquier aeropuerto).
/// </summary>
public sealed class MovementCounter
{
    private readonly double[] _times;
    private int _next;
    private int _count;

    public MovementCounter(int capacity = 256) => _times = new double[capacity];

    public void Record(double simTimeS)
    {
        _times[_next] = simTimeS;
        _next = (_next + 1) % _times.Length;
        if (_count < _times.Length)
            _count++;
    }

    /// <summary>Movimientos en los últimos <paramref name="windowS"/> segundos hasta <paramref name="nowS"/>.</summary>
    public int CountSince(double nowS, double windowS = 3600)
    {
        var n = 0;
        for (var i = 0; i < _count; i++)
        {
            var t = _times[i];
            if (t > nowS - windowS && t <= nowS)
                n++;
        }
        return n;
    }

    public void Clear() => (_next, _count) = (0, 0);
}
