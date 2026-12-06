using SimATC.Core.Engine;

namespace SimATC.Core.Tests.Engine;

/// <summary>El contador de movimientos de la última hora (ADR-212): ventana con el reloj del motor y búfer circular.</summary>
public class MovementCounterTests
{
    [Fact]
    public void Counts_only_the_movements_inside_the_window()
    {
        var c = new MovementCounter();
        foreach (var t in new[] { 100.0, 1000, 3000, 3700, 4000 })
            c.Record(t);
        Assert.Equal(4, c.CountSince(4000));         // 1000..4000 (100 quedó fuera)
        Assert.Equal(2, c.CountSince(4000, 600));     // 3700 y 4000
        Assert.Equal(3, c.CountSince(3600));          // un instante futuro (4000) no cuenta
    }

    [Fact]
    public void A_full_ring_keeps_the_newest_and_clear_empties_it()
    {
        var c = new MovementCounter(4);
        for (var t = 1; t <= 6; t++)
            c.Record(t * 10);
        Assert.Equal(4, c.CountSince(60));            // 30, 40, 50, 60: los dos primeros se sobrescribieron
        Assert.Equal(2, c.CountSince(60, 15));        // 50 y 60
        c.Clear();
        Assert.Equal(0, c.CountSince(60));
    }
}
