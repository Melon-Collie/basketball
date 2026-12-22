using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>The C# builds the launch the JavaScript builds, from every input in the traces.</summary>
public class LaunchParityTests
{
    [Fact]
    public void EveryLaunchMatches()
    {
        int none = 0;
        foreach (JsonElement c in ShotTrace.Cases("launches.json"))
        {
            LaunchInput inp = ShotTrace.LaunchInput(c);
            string what = c.GetRawText()[..Math.Min(160, c.GetRawText().Length)];
            BuiltLaunch? L = LaunchModel.BuildLaunch(inp);
            LaunchSensitivity? sens = NoiseModel.Sensitivity(inp);
            Assert.True(c.Given("sens") == sens is not null, $"{what}: sensitivity");
            if (sens is LaunchSensitivity s)
            {
                ShotTrace.Close(c.GetProperty("sens")[0], s.LatPerRad, what + ": latPerRad");
                ShotTrace.Close(c.GetProperty("sens")[1], s.DepPerFrac, what + ": depPerFrac");
            }
            Assert.True(c.Given("out") == L is not null, $"{what}: whether there is a launch at all");
            if (L is null) { none++; continue; }
            JsonElement o = c.GetProperty("out");
            ShotTrace.Close(o.GetProperty("pos"), L.Pos, what + ": pos");
            ShotTrace.Close(o.GetProperty("vel"), L.Vel, what + ": vel");
            ShotTrace.Close(o.GetProperty("ideal"), L.Ideal, what + ": ideal");
            ShotTrace.Close(o.GetProperty("elev"), L.Elev, what + ": elev");
            ShotTrace.Close(o.GetProperty("target"), L.Target, what + ": target");
            Assert.Equal(inp.Player, L.From);

            RimPlaneOffset? off = LaunchModel.RimPlaneOffset(L, inp.Player);
            Assert.True(c.Given("offset") == off is not null, $"{what}: rimPlaneOffset");
            if (off is RimPlaneOffset q)
            {
                ShotTrace.Close(c.GetProperty("offset")[0], q.Lat, what + ": lat");
                ShotTrace.Close(c.GetProperty("offset")[1], q.Dep, what + ": dep");
                ShotTrace.Close(c.GetProperty("offset")[2], q.T, what + ": t");
            }
            ShotResult r = Physics.SimulateShot(L, new ShotOptions { Quick = true });
            Assert.True(c.GetProperty("made").GetBoolean() == r.Made && c.GetProperty("label").GetString() == r.Label, $"{what}: {c.GetProperty("label")} became {r.Label}");
        }
        Assert.True(none > 0, "the traces should hold launches that cannot be built");
    }

    [Fact]
    public void TheModelCalibratesItselfToTheSameConstants()
    {
        JsonElement k = ShotTrace.Cases("launch-settings.json", "constants")[0];
        ShotTrace.Close(k.GetProperty("K_SPEED"), LaunchSettings.Default.KSpeed, "K_SPEED");
        ShotTrace.Close(k.GetProperty("F_LAT"), LaunchSettings.Default.FLat, "F_LAT");
        ShotTrace.Close(k.GetProperty("F_DEP"), LaunchSettings.Default.FDep, "F_DEP");
        foreach (JsonElement c in ShotTrace.Cases("launch-settings.json", "calibrate"))
        {
            LaunchSettings s = LaunchSettings.Calibrated(c.Dbl("dist"));
            ShotTrace.Close(c.GetProperty("K_SPEED"), s.KSpeed, "K_SPEED"); ShotTrace.Close(c.GetProperty("F_LAT"), s.FLat, "F_LAT"); ShotTrace.Close(c.GetProperty("F_DEP"), s.FDep, "F_DEP");
            // calibrating a second time starts from scratch, and lands in the same place
            var again = LaunchModel.Calibrate(s, c.Dbl("dist"));
            Assert.Equal(again.Before, again.After);
        }
    }

    [Fact]
    public void GlassTargetMatches()
    {
        int works = 0;
        foreach (JsonElement c in ShotTrace.Cases("launch-settings.json", "glassTarget"))
        {
            GlassAim g = LaunchModel.GlassTarget(c.GetProperty("player").Vec2Of(), ShotTrace.Kind(c.GetProperty("kind").GetString()), c.Dbl("aimX"),
                c.DblOrNull("relZ"), c.Vec3OrNull("pos"), ShotTrace.Form(c));
            JsonElement o = c.GetProperty("out");
            Assert.Equal(o.GetProperty("works").GetBoolean(), g.Works);
            ShotTrace.Close(o.GetProperty("target"), g.Target, "glass target");
            ShotTrace.Close(o.GetProperty("range"), g.Range, "glass range");
            if (g.Works) works++;
        }
        Assert.True(works > 0);
    }
}
