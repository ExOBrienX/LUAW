using SimATC.Core.Engine;

namespace SimATC.Core.Tests.Engine;

/// <summary>ADR-182 (prueba de Marco en EGCC): todos los pesados despegaban al 80 % de la pista; uno liviano despega antes.</summary>
public class TakeoffLoadTests
{
    [Theory]
    [InlineData(1000, 3.7, 150)]
    [InlineData(4000, 3.3, 155)]
    [InlineData(7000, 3.0, 160)]
    [InlineData(0, 3.0, 160)] // sin tramo conocido, como siempre
    public void A_heavy_on_a_shorter_leg_accelerates_more(double legNm, double accel, double vr)
    {
        var p = AircraftPerformance.ForLeg(AircraftPerformance.HeavyJet, legNm);
        Assert.Equal(accel, p.TakeoffAccelKtPerS);
        Assert.Equal(vr, p.RotateSpeedKt);
    }

    [Fact]
    public void Medium_jets_only_change_on_short_hops_and_turboprops_never()
    {
        Assert.Equal(4.4, AircraftPerformance.ForLeg(AircraftPerformance.MediumJet, 500).TakeoffAccelKtPerS);
        Assert.Equal(AircraftPerformance.MediumJet, AircraftPerformance.ForLeg(AircraftPerformance.MediumJet, 2000));
        Assert.Equal(AircraftPerformance.Turboprop, AircraftPerformance.ForLeg(AircraftPerformance.Turboprop, 200));
    }
}
