namespace SimATC.Core.Tests.Engine;

// Diez salidas por pista (RF-18) separadas de ScelGroundTests en clases propias (0.9.8): xUnit corre en paralelo clases
// distintas pero no los casos de una misma clase, y estos ~60 s dejaban toda la suite esperando a esa clase.

/// <summary>Diez salidas desde toda la plataforma, partiendo en su puesto.</summary>
public sealed class ScelTenDeparturesFromStandTests
{
    [Theory]
    [InlineData("35L")]
    [InlineData("17L")]
    [InlineData("35R")]
    [InlineData("17R")]
    public void TenDepartures_FromAllOverTheApron_AllTakeOff(string runway) => ScelGroundTests.TenDepartures(runway, 0, flows: false);
}

/// <summary>Lo mismo, partiendo 6 m adelantadas.</summary>
public sealed class ScelTenDeparturesAheadTests
{
    [Theory]
    [InlineData("35L")]
    [InlineData("17L")]
    [InlineData("35R")]
    [InlineData("17R")]
    public void TenDepartures_FromAllOverTheApron_AllTakeOff(string runway) => ScelGroundTests.TenDepartures(runway, 6, flows: false);
}

/// <summary>Lo mismo con los sentidos de circulación automáticos de la pista en uso (ADR-067).</summary>
public sealed class ScelTenDeparturesWithFlowsTests
{
    [Theory]
    [InlineData("35L")]
    [InlineData("17L")]
    [InlineData("35R")]
    [InlineData("17R")]
    public void TenDepartures_WithTaxiFlows_AllTakeOff(string runway) => ScelGroundTests.TenDepartures(runway, 6, flows: true);
}
