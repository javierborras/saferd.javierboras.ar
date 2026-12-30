using Deco.Tmp;
using System.Text;

bool live = args.SequenceEqual(new[]{"--temporary-crud"});
if (live) File.WriteAllText("crud.status","Esperando credenciales"+Environment.NewLine);
if (live || args.Contains("--read"))
{
    Console.Write("Correo del propietario: ");
    var user = Console.ReadLine()!;
    Console.Write("Clave actual (oculta): ");
    var password = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (password.Length > 0) password.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
    }
    Console.WriteLine();
    try
    {
        using var client = new NatClient(Environment.GetEnvironmentVariable("Router") ?? throw new InvalidOperationException("Falta Router"), File.ReadAllText(Environment.GetEnvironmentVariable("DecoPinPath") ?? "deco.pin").Trim(), user, password.ToString());
        password.Clear();
        if (live) {
            await LiveCrud.Run(client);
            LiveCrud.Log("CRUD OK");
            return;
        }
        var rules = await client.ListAsync();
        foreach (var rule in rules) Console.WriteLine($"{rule.Name}: {rule.ExternalPort} -> {rule.InternalPort}");
        File.WriteAllText("check.status", $"OK: {rules.Count} reglas");
    }
    catch (Exception e)
    {
        if(live){LiveCrud.Log("Error: "+e.GetType().Name+" "+(e is InvalidOperationException or InvalidDataException ? e.Message : "")); Environment.ExitCode=1;return;}
        Console.WriteLine(e);
        File.WriteAllText("check.status", e.GetType().Name + " " + (e is InvalidDataException ? e.Message : "") + " " + e.StackTrace?.Split('\n')[0]);
    }
    return;
}

await Checks.Run();
