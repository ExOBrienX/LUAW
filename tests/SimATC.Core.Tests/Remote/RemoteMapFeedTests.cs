using System.Text.Json;
using SimATC.Core.Efb;
using SimATC.Core.Geo;
using SimATC.Core.Remote;
using SimATC.Core.Tests.Airports;

namespace SimATC.Core.Tests.Remote;

/// <summary>Los mensajes del mapa de la segunda pantalla: aeropuerto y plan con lo que dibuja el radar de LUAW (ADR-220).</summary>
public class RemoteMapFeedTests
{
    [Fact]
    public void Airports_carry_the_taxi_graph_runways_stands_and_holds()
    {
        var airport = TestAirports.Small();
        using var doc = JsonDocument.Parse(RemoteMapFeed.BuildAirports([airport]));
        Assert.Equal("airports", doc.RootElement.GetProperty("t").GetString());
        var a = doc.RootElement.GetProperty("list")[0];
        Assert.Equal(airport.Icao, a.GetProperty("icao").GetString());
        var nodes = a.GetProperty("nodes").GetArrayLength() / 2;
        Assert.True(nodes >= airport.TaxiPoints.Count);
        // Los tramos se refieren a nodos que existen.
        foreach (var i in a.GetProperty("taxi").EnumerateArray())
            Assert.InRange(i.GetInt32(), 0, nodes - 1);
        Assert.Equal(0, a.GetProperty("pave").GetArrayLength() % 3);
        var rwy = a.GetProperty("rwy")[0];
        Assert.Equal("18", rwy[5].GetString());
        Assert.Equal("36", rwy[6].GetString());
        Assert.Equal(airport.Parkings.Count(p => p.Type != SimATC.Core.Airports.ParkingType.Vehicle), a.GetProperty("stands").GetArrayLength());
        Assert.True(a.GetProperty("holds").GetArrayLength() >= 2);
    }

    [Fact]
    public void Plan_carries_runway_roles_procedures_and_the_taxi_route()
    {
        // TEST DATA: puntos inventados.
        GeoPoint a = new(-10, -60), b = new(-10.1, -60), c = new(-10.2, -60.1);
        var data = new RemotePlanData(["18"], ["36"], [(a, 180.0)], [a, b, c], [(a, "AAA"), (c, "CCC")],
            [new RemoteProcedure(RemoteProcedureKind.Star, "TEST1A", [new RemoteSegment([b, c], true)], [new RemoteWaypoint("BBB", b, "≥5000", false)])],
            [a, b], b, 6000);
        using var doc = JsonDocument.Parse(RemoteMapFeed.BuildPlan(data));
        var r = doc.RootElement;
        Assert.Equal("plan", r.GetProperty("t").GetString());
        Assert.Equal(6000, r.GetProperty("ta").GetDouble());
        Assert.Equal("18", r.GetProperty("arr")[0].GetString());
        Assert.Equal("36", r.GetProperty("dep")[0].GetString());
        Assert.Equal(3, r.GetProperty("flow").GetArrayLength());
        Assert.Equal(6, r.GetProperty("line").GetArrayLength());
        var proc = r.GetProperty("procs")[0];
        Assert.Equal("star", proc.GetProperty("kind").GetString());
        Assert.True(proc.GetProperty("segs")[0].GetProperty("ap").GetBoolean());
        Assert.Equal("≥5000", proc.GetProperty("wps")[0][3].GetString());
        Assert.Equal(4, r.GetProperty("taxi").GetArrayLength());
        Assert.Equal(2, r.GetProperty("hold").GetArrayLength());
    }

    [Fact]
    public void Radar_targets_carry_silhouette_span_and_holding()
    {
        var feed = new EfbRadarFeed();
        var json = feed.Build(new EfbOwnship(new GeoPoint(-10, -60), 0, 1000, 0, true, 3, 35.8),
            [new EfbTarget(1, "TST1", "A320", new GeoPoint(-10.01, -60), 90, 1000, 0, true, false, Shape: 3, SpanM: 34.1, Holding: true, Phase: "Rodaje")],
            0, null);
        using var doc = JsonDocument.Parse(json.ToArray());
        var t = doc.RootElement.GetProperty("traffic")[0];
        Assert.Equal(3, t.GetProperty("sh").GetInt32());
        Assert.Equal(34.1, t.GetProperty("span").GetDouble());
        Assert.True(t.GetProperty("hold").GetBoolean());
        Assert.Equal("Rodaje", t.GetProperty("phase").GetString());
        Assert.Equal(35.8, doc.RootElement.GetProperty("me").GetProperty("span").GetDouble());
    }
}
