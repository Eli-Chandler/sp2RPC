using System.Net;
using System.Text;
using Newtonsoft.Json.Linq;
using SimplePlanesRpc;

var endpoint = Environment.GetEnvironmentVariable("SIMULATOR_URL") ?? "http://localhost:8080/";
var key = Environment.GetEnvironmentVariable("SEAT_KEY") ?? throw new InvalidOperationException("Set SEAT_KEY");
using var backend = new Arena(new Uri(endpoint), key);
using var host = new Host(IPAddress.Parse(Environment.GetEnvironmentVariable("RPC_BIND") ?? "127.0.0.1"), ushort.Parse(Environment.GetEnvironmentVariable("RPC_PORT") ?? "50000"));
_ = Task.Run(backend.Receive);
while (true)
{
    backend.Update();
    host.Update();
    Thread.Sleep(2);
}

sealed class Arena : ISimulator, IDisposable
{
    readonly HttpClient http;
    JObject latest;
    JObject current;
    public Arena(Uri url, string key)
    {
        http = new HttpClient { BaseAddress = url, Timeout = TimeSpan.FromSeconds(6) };
        http.DefaultRequestHeaders.Add("X-Seat-Key", key);
    }
    public async Task Receive()
    {
        while (true)
        {
            try
            {
                using var stream = await http.GetStreamAsync("stream");
                using var input = new StreamReader(stream);
                while (await input.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) is string line)
                {
                    var state = JObject.Parse(line);
                    Interlocked.Exchange(ref latest, state);
                    if ((string)state["phase"] == "done") return;
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
            Interlocked.Exchange(ref latest, new JObject { ["session"] = "offline", ["phase"] = "disconnected", ["planes"] = new JArray() });
            await Task.Delay(250);
        }
    }
    public void Update()
    {
        var next = Interlocked.Exchange(ref latest, null);
        if (next == null) return;
        current = next;
        SimplePlanes.Publish(this, current);
    }
    public void Apply(JObject inputs)
    {
        var test = (string)current["phase"] == "test";
        var body = test ? new JObject { ["token"] = current["session"], ["controls"] = inputs } : inputs;
        body["round"] = current["round"];
        using var content = new StringContent(body.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json");
        using var response = http.PostAsync(test ? "sample" : "control", content).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }
    public async Task<byte[]> Capture(double yaw, double pitch, double distance)
    {
        using var content = new StringContent(new JObject { ["yaw"]=yaw, ["pitch"]=pitch, ["distance"]=distance }.ToString(),Encoding.UTF8,"application/json");
        using var response = await http.PostAsync("screenshot",content);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }
    public Task<byte[]> Screenshot() => http.GetByteArrayAsync("screenshot");
    public void Release() => Apply(new JObject
    {
        ["pitch"] = 0, ["roll"] = 0, ["yaw"] = 0,
        ["podPitch"] = 0, ["podYaw"] = 0, ["podZoom"] = 0,
        ["fire"] = false, ["fireWeapon"] = false, ["countermeasures"] = false,
        ["nextWeapon"] = false, ["previousWeapon"] = false,
        ["nextTarget"] = false, ["previousTarget"] = false,
        ["cycleTargetingMode"] = false
    });
    public void Dispose() => http.Dispose();
}
