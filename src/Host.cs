using System.Linq;
using System;
using KRPC.Server;
using KRPC;
using KRPC.Service;
using KRPC.Server.TCP;
using System.Net;

namespace SimplePlanesRpc;

public sealed class Host : IDisposable
{
    readonly Core core;
    readonly Guid id = Guid.NewGuid();
    static void Accept(object sender, ClientRequestingConnectionEventArgs e) => e.Request.Allow();
    public Host(IPAddress address, ushort port)
    {
        core = Core.Instance;
        Configuration.Instance.AdaptiveRateControl = false;
        core.OnClientRequestingConnection += Accept;
        core.Version = "0.8.0";
        CallContext.GameScene = GameScene.Flight;
        var tcp = new TCPServer(address, port);
        core.Add(new KRPC.Server.Server(id, Protocol.ProtocolBuffersOverTCP, "SimplePlanes", new KRPC.Server.Delimited.Server(tcp)));
        core.StartAll();
    }
    public bool Connected(Guid id) => core.Clients.Any(client => client.Guid == id);
    public bool HasClients => core.Clients.Any();
    public void Update() { core.Update(); core.EndFrame(); }
    public void Dispose()
    {
        core.OnClientRequestingConnection -= Accept;
        core.Remove(id);
    }
}
