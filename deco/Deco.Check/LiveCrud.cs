using Deco.Tmp;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

static class LiveCrud
{
    public static void Log(string text)
    {
        Console.WriteLine(text);
        File.AppendAllText("crud.status",text+Environment.NewLine);
    }
    static Socket Reserve()
    {
        var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp){ExclusiveAddressUse=true};
        socket.Bind(new IPEndPoint(IPAddress.Any,0));
        return socket;
    }
    static void Require(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
    }
    public static async Task Run(NatClient client)
    {
        var ip = Environment.GetEnvironmentVariable("RdpLanIp") ?? throw new InvalidOperationException("Falta RdpLanIp");
        var expected = Environment.GetEnvironmentVariable("ExpectedRdpPort") ?? throw new InvalidOperationException("Falta ExpectedRdpPort");
        var original=await client.ListAsync();
        var ids=original.Select(r=>r.Id).ToHashSet();
        Require(original.Count==3 && ids.Count==3 && original.All(r=>r.InternalIp==ip && r.Protocol=="all" &&
            ((r.Name,r.ExternalPort,r.InternalPort) is ("HTTP","80","80") or ("HTTPS","443","443") || (r.Name == "RDP" && r.ExternalPort == expected && r.InternalPort == "3389"))) &&
            original.Select(r=>r.Name).Distinct().Count()==3,"Tabla inicial inesperada");
        Log("Inicial: HTTP, HTTPS y RDP verificadas");
        using var a=Reserve();
        using var b=Reserve();
        int p=((IPEndPoint)a.LocalEndPoint!).Port, q=((IPEndPoint)b.LocalEndPoint!).Port;
        Require(p>=49152 && q>=49152 && p!=q,"Puertos no aptos");
        var temp=NatRule.Create("TestCS"+Convert.ToHexString(RandomNumberGenerator.GetBytes(6)),"tcp",p,ip,p);
        string? id=null;
        bool Originals(IReadOnlyList<NatRule> rows)=>original.All(x=>rows.Any(x.SameAs));
        bool Mine(NatRule x)=>!string.IsNullOrEmpty(x.Id)&&!ids.Contains(x.Id)&&(id==null||id==x.Id)
            && x.Name==temp.Name && x.Protocol=="tcp" && x.InternalIp==ip && x.InternalPort==temp.InternalPort
            && (x.ExternalPort==temp.ExternalPort||x.ExternalPort==q.ToString());
        async Task<NatRule> Verify(int port)
        {
            await Task.Delay(800);
            var rows=await client.ListAsync();
            Require(rows.Count==4 && Originals(rows),"Tabla inesperada");
            var found=rows.Single(Mine);
            Require(found.ExternalPort==port.ToString(),"Puerto incorrecto");
            return found;
        }
        Log($"Temporal {temp.Name}: TCP {p} -> {q}, interno {p}");
        ConsoleCancelEventHandler handler=(_,e)=>e.Cancel=true;
        Console.CancelKeyPress+=handler;
        try
        {
            id=await client.AddAsync(temp);
            var row=await Verify(p);
            Log("Alta verificada: 4 reglas, originales intactas");
            await client.UpdateAsync(row with {ExternalPort=q.ToString()});
            await Verify(q);
            Log("Edición verificada: mismo ID, originales intactas");
        }
        finally
        {
            bool restored=false;
            for(int i=0;i<3&&!restored;i++)
            {
                try
                {
                    await Task.Delay(700);
                    var rows=await client.ListAsync();
                    var match=rows.SingleOrDefault(Mine);
                    if(match!=null && rows.Count(x=>x.Id==match.Id)==1)
                    {
                        await client.DeleteAsync(match.Id);
                        Log("Baja aceptada por el Deco");
                    }
                    await Task.Delay(900);
                    rows=await client.ListAsync();
                    Require(rows.Count==3 && Originals(rows),"Tabla no restaurada");
                    await Task.Delay(1000);
                    rows=await client.ListAsync();
                    restored=rows.Count==3 && Originals(rows);
                }
                catch(Exception ex){Log("Revisión de limpieza: "+ex.GetType().Name);}
            }
            Console.CancelKeyPress-=handler;
            Log(restored?"Final: dos lecturas idénticas a la tabla original de 3 reglas":"ALERTA: restauración sin confirmar");
            Require(restored,"Revisar regla temporal");
        }
    }
}
