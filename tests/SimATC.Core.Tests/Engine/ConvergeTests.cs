using SimATC.Core.Engine;
using SimATC.Core.Geo;

namespace SimATC.Core.Tests.Engine;

/// <summary>
/// Calles que convergen en ángulo (ADR-217, Headless de EGLL y KMIA): el que avanza no deja su silueta a menos de
/// <see cref="GroundCoordinator.ConvergeMarginM"/> de la del que espera en la otra rama.
/// </summary>
public class ConvergeTests
{
    // TEST DATA: calle recta hacia el este (300 m); otra rama llega desde el suroeste a 45° y se une en x = 200.
    private static readonly Polyline East = new([new LocalPoint(0, 0), new LocalPoint(300, 0)]);
    private const double Span = 36;

    private static LocalPoint OnBranch(double metersBeforeMerge) =>
        new(200 - metersBeforeMerge * Math.Sqrt(0.5), -metersBeforeMerge * Math.Sqrt(0.5));

    [Fact]
    public void Stops_before_touching_one_waiting_on_a_converging_branch()
    {
        var other = OnBranch(40);
        var stop = GroundCoordinator.ConvergeStop(East, 60, double.PositiveInfinity, Span, other, 45, Span);
        Assert.NotNull(stop);
        Assert.InRange(stop!.Value, 100, 200);
        var p = East.PointAt(stop.Value);
        Assert.True(GroundCoordinator.FootprintClearanceM(p, 90, Span, other, 45, Span) >= GroundCoordinator.ConvergeMarginM);
        // Con el paso siguiente ya tocaría: se detiene lo más adelante posible, no antes de tiempo.
        Assert.True(GroundCoordinator.FootprintClearanceM(East.PointAt(stop.Value + 2 * GroundCoordinator.HitboxStepM), 90, Span, other, 45, Span)
                    < GroundCoordinator.ConvergeMarginM);
        Assert.False(GroundCoordinator.SeparationLost(p, 90, Span, other, 45, Span, 45));
    }

    [Fact]
    public void Ignores_parallel_far_and_already_passed_traffic()
    {
        // En paralelo (otra regla), lejos y uno que ya quedó atrás mientras se aleja.
        Assert.Null(GroundCoordinator.ConvergeStop(East, 0, double.PositiveInfinity, Span, new LocalPoint(100, -43), 90, Span));
        Assert.Null(GroundCoordinator.ConvergeStop(East, 0, double.PositiveInfinity, Span, OnBranch(150), 45, Span));
        Assert.Null(GroundCoordinator.ConvergeStop(East, 230, double.PositiveInfinity, Span, OnBranch(20), 45, Span));
    }

    [Fact]
    public void Gives_way_clear_of_what_the_other_will_sweep_when_the_other_goes_first()
    {
        // El de la rama cede al que viene por la calle principal (va primero): no se detiene donde su silueta invade lo que
        // el otro va a recorrer al pasar por la unión (EGLL, L56/L57 hacia A13).
        var branch = new Polyline([OnBranch(150), new LocalPoint(200, 0), new LocalPoint(300, 0)]);
        var other = new LocalPoint(120, 0);
        Assert.Null(GroundCoordinator.ConvergeStop(branch, 40, double.PositiveInfinity, Span, other, 90, Span));
        var stop = GroundCoordinator.ConvergeStop(branch, 40, double.PositiveInfinity, Span, other, 90, Span, East, 120);
        Assert.NotNull(stop);
        var p = branch.PointAt(stop!.Value);
        for (var u = 120.0; u <= 240; u += 2)
            Assert.True(GroundCoordinator.FootprintClearanceM(p, 45, Span, East.PointAt(u), 90, Span) >= GroundCoordinator.ConvergeMarginM - 1, $"u = {u}");
    }

    [Fact]
    public void A_narrow_merge_counts_the_room_between_wingtips()
    {
        // Colas que se juntan en ángulo cerrado (ADR-219, KMIA N y P hacia M2): el otro espera a 15° y 25 m al costado de la
        // calle; pasar a su lado dejaría las puntas de ala superpuestas.
        var other = new LocalPoint(160, -25);
        var stop = GroundCoordinator.ConvergeStop(East, 60, double.PositiveInfinity, Span, other, 75, Span);
        Assert.NotNull(stop);
        Assert.True(stop!.Value < 160);
        // En la misma calle (de lado menos que PathLateralM) es seguir al de adelante: otra regla.
        Assert.Null(GroundCoordinator.ConvergeStop(East, 60, double.PositiveInfinity, Span, new LocalPoint(160, -5), 85, Span));
    }

    [Fact]
    public void Does_not_look_past_its_own_limit()
    {
        // Ya se detiene antes por el de adelante (límite en 40 m): la otra rama no lo cambia.
        Assert.Null(GroundCoordinator.ConvergeStop(East, 0, 40, Span, OnBranch(40), 45, Span));
    }
}
