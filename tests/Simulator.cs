using System.Net;
using Newtonsoft.Json.Linq;
using SimplePlanesRpc;

using var host = new Host(IPAddress.Loopback, ushort.Parse(args[0]));
var simulator = new Simulator();
var clock = System.Diagnostics.Stopwatch.StartNew();
var state = new JObject
{
    ["phase"] = "flight",
    ["session"] = "initial",
    ["planes"] = simulator.Planes
};
int active = 0;
var input = Task.Run(Console.ReadLine);
while (true)
{
    if (input.IsCompleted)
    {
        var command = await input;
        if (command == null) break;
        if (command == "switch") active = 1;
        simulator.Planes[0]["dead"] = command == "destroy";
        if (command == "respawn") state["session"] = Guid.NewGuid().ToString();
        input = Task.Run(Console.ReadLine);
    }
    state["elapsed"] = clock.Elapsed.TotalSeconds;
    SimplePlanes.Publish(simulator, state, active);
    host.Update();
    Thread.Sleep(2);
}

sealed class Simulator : ISimulator
{
    int Active => SimplePlanes.ActiveAircraft.Id;
    public readonly JArray Planes = JArray.Parse(File.ReadAllText("tests/flight.json"));
    public double Height(double x, double z, bool bedrock) => bedrock ? x - z : Math.Max(0, x - z);
    public void Apply(JObject inputs) => ((JObject)Planes[Active]["applied"]).Merge(inputs);
    public void Release() => Planes[Active]["applied"] = new JObject { ["podPitch"] = 0, ["fireWeapon"] = false };
    public Task<byte[]> Screenshot() => Task.FromResult("image"u8.ToArray());
    public Task<byte[]> Capture(double yaw, double pitch, double distance) => Screenshot();
}
