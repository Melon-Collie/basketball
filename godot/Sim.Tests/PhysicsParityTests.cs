using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>The C# flight of a ball is the JavaScript's: every case in the traces, replayed.</summary>
public class PhysicsParityTests
{
    [Fact]
    public void EveryFlightMatches()
    {
        var labels = new HashSet<string>();
        foreach (JsonElement c in ShotTrace.Cases("flights.json"))
        {
            var launch = new Launch(c.GetProperty("pos").Vec3Of(), c.GetProperty("vel").Vec3Of());
            var opts = new ShotOptions
            {
                Quick = c.GetProperty("quick").GetBoolean(),
                TMax = c.DblOrNull("tMax"),
                FloorBounces = c.Given("floorBounces") ? c.GetProperty("floorBounces").GetInt32() : null,
                Hands = ShotTrace.Hands(c),
            };
            ShotResult r = Physics.SimulateShot(launch, opts);
            JsonElement o = c.GetProperty("out");
            string what = $"{c.GetProperty("tag").GetString()} from {launch.Pos} at {launch.Vel}";

            Assert.True(o.GetProperty("label").GetString() == r.Label, $"{what}: label {o.GetProperty("label")} became {r.Label}");
            Assert.True(o.GetProperty("made").GetBoolean() == r.Made, $"{what}: made");
            Assert.True(o.GetProperty("blocked").GetBoolean() == r.Blocked, $"{what}: blocked");
            Assert.True(o.GetProperty("tipped").GetBoolean() == r.Tipped, $"{what}: tipped");
            Assert.True(o.GetProperty("goaltend").GetBoolean() == r.Goaltend, $"{what}: goaltend");
            Assert.True((o.Given("touchBy") ? o.GetProperty("touchBy").GetInt32() : (int?)null) == r.TouchBy, $"{what}: touchBy");
            ShotTrace.Close(o.GetProperty("madeAt"), r.MadeAt, $"{what}: madeAt");
            ShotTrace.Close(o.GetProperty("touchT"), r.TouchT, $"{what}: touchT");

            JsonElement contacts = o.GetProperty("contacts");
            Assert.True(contacts.GetArrayLength() == r.Contacts.Count, $"{what}: {contacts.GetArrayLength()} contacts became {r.Contacts.Count}");
            for (int i = 0; i < r.Contacts.Count; i++)
            {
                JsonElement k = contacts[i];
                Contact got = r.Contacts[i];
                string at = $"{what}: contact {i}";
                Assert.True(k[0].GetString() == ShotTrace.TypeName(got.Type), $"{at}: {k[0]} became {got.Type}");
                ShotTrace.Close(k[1], got.T, at + " t"); ShotTrace.Close(k[2], got.X, at + " x"); ShotTrace.Close(k[3], got.Y, at + " y"); ShotTrace.Close(k[4], got.Z, at + " z");
                ShotTrace.Close(k[5], got.Before, at + " before"); ShotTrace.Close(k[6], got.After, at + " after");
                Assert.True((k[7].GetInt32() == 1) == got.Back, $"{at}: back");
            }

            Assert.True(o.GetProperty("n").GetInt32() == r.Path.Count, $"{what}: {o.GetProperty("n")} path points became {r.Path.Count}");
            foreach (JsonElement s in o.GetProperty("path").EnumerateArray())
            {
                PathPoint q = r.Path[s[0].GetInt32()];
                string at = $"{what}: path point {s[0]}";
                ShotTrace.Close(s[1], q.T, at + " t"); ShotTrace.Close(s[2], q.X, at + " x"); ShotTrace.Close(s[3], q.Y, at + " y"); ShotTrace.Close(s[4], q.Z, at + " z");
            }
            // the points in between are not in the trace one by one, but their sums are
            double st = 0, sx = 0, sy = 0, sz = 0;
            foreach (PathPoint q in r.Path) { st += q.T; sx += q.X; sy += q.Y; sz += q.Z; }
            JsonElement sum = o.GetProperty("sum");
            ShotTrace.Close(sum[0], st, what + ": sum of t"); ShotTrace.Close(sum[1], sx, what + ": sum of x");
            ShotTrace.Close(sum[2], sy, what + ": sum of y"); ShotTrace.Close(sum[3], sz, what + ": sum of z");
            labels.Add(r.Label);
        }
        // the traces are meant to reach every outcome there is
        foreach (string label in new[] { "Blocked", "Goaltending", "Swish", "Bank", "In off the rim", "Airball", "Off the glass",
                                         "Off the back of the backboard", "In and out", "Front rim", "Back iron", "Off the side" })
            Assert.Contains(label, labels);
    }

    [Fact]
    public void BounceMatches()
    {
        foreach (JsonElement c in ShotTrace.Cases("pieces.json", "bounce"))
            ShotTrace.Close(c.GetProperty("out"), Physics.Bounce(c.GetProperty("vel").Vec3Of(), c.GetProperty("n").Vec3Of(), c.Dbl("e"), c.Dbl("mu")), "bounce");
    }

    [Fact]
    public void RimContactMatches()
    {
        foreach (JsonElement c in ShotTrace.Cases("pieces.json", "rimContact"))
        {
            RimHit? k = Physics.RimContact(c.GetProperty("c").Vec3Of());
            Assert.Equal(c.Given("out"), k is not null);
            if (k is not RimHit hit) continue;
            JsonElement o = c.GetProperty("out");
            ShotTrace.Close(o.GetProperty("p"), hit.P, "rim p"); ShotTrace.Close(o.GetProperty("n"), hit.N, "rim n"); ShotTrace.Close(o.GetProperty("depth"), hit.Depth, "rim depth");
        }
    }

    [Fact]
    public void ArmContactMatches()
    {
        foreach (JsonElement c in ShotTrace.Cases("pieces.json", "armContact"))
        {
            ArmHit? k = Physics.ArmContact(c.GetProperty("c").Vec3Of(), ShotTrace.Hand(c.GetProperty("hand")), c.Dbl("t"));
            Assert.Equal(c.Given("out"), k is not null);
            if (k is not ArmHit hit) continue;
            JsonElement o = c.GetProperty("out");
            ShotTrace.Close(o.GetProperty("p"), hit.P, "arm p"); ShotTrace.Close(o.GetProperty("n"), hit.N, "arm n"); ShotTrace.Close(o.GetProperty("depth"), hit.Depth, "arm depth");
            ShotTrace.Close(o.GetProperty("u"), hit.U, "arm u"); ShotTrace.Close(o.GetProperty("v"), hit.V, "arm v");
        }
    }

    [Fact]
    public void IdealSpeedAndLaunchVelocityMatch()
    {
        foreach (JsonElement c in ShotTrace.Cases("pieces.json", "idealSpeed"))
        {
            Vec3 from = c.GetProperty("from").Vec3Of(), target = c.GetProperty("target").Vec3Of();
            double? v = Physics.IdealSpeed(from, target, c.Dbl("elev"));
            ShotTrace.Close(c.GetProperty("out"), v, "idealSpeed");
            ShotTrace.Close(c.GetProperty("vel"), Physics.LaunchVelocity(from, target, v ?? 20, c.Dbl("elev"), c.Dbl("az")), "launchVelocity");
        }
    }
}
