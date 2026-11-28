using System.Net;
using System.Net.Sockets;
using Makaretu.Dns;

namespace ShiftBridge.Platform.Trainer;

public sealed record DiscoveredTrainer(string Name, string Host, int Port, IReadOnlyDictionary<string, string> Txt)
{
    public override string ToString() => $"{Name} ({Host}:{Port})";
}

/// <summary>Recherche mDNS des trainers DirCon (Wahoo KICKR, Zwift Hub…) : service _wahoo-fitness-tnp._tcp.</summary>
public static class TrainerDiscovery
{
    public static async Task<List<DiscoveredTrainer>> BrowseAsync(TimeSpan duration, CancellationToken ct = default)
    {
        // Instances vues (SRV + TXT) et adresses IPv4 vues, appariées à la fin : l'adresse (A) peut arriver dans une réponse
        // SÉPARÉE de celle qui annonce l'instance (certains firmwares), le trainer était alors ignoré.
        var instances = new Dictionary<string, (string Target, int Port, Dictionary<string, string> Txt)>();
        var addresses = new Dictionary<string, IPAddress>(StringComparer.OrdinalIgnoreCase);
        var gate = new object();
        using var mdns = new MulticastService();
        using var sd = new ServiceDiscovery(mdns);

        mdns.AnswerReceived += (_, e) =>
        {
            try
            {
                lock (gate) CollectAddresses(e.Message.Answers.Concat(e.Message.AdditionalRecords), addresses);
            }
            catch { /* réponse mal formée : ignorée */ }
        };

        sd.ServiceInstanceDiscovered += (_, e) =>
        {
            try
            {
                var records = e.Message.Answers.Concat(e.Message.AdditionalRecords).ToList();
                var srv = records.OfType<SRVRecord>().FirstOrDefault(r => r.Name == e.ServiceInstanceName);
                if (srv is null) return;

                var txt = new Dictionary<string, string>();
                foreach (var t in records.OfType<TXTRecord>().Where(t => t.Name == e.ServiceInstanceName))
                    foreach (var s in t.Strings)
                    {
                        int i = s.IndexOf('=');
                        if (i > 0) txt[s[..i]] = s[(i + 1)..];
                    }

                string name = e.ServiceInstanceName.Labels.FirstOrDefault() ?? e.ServiceInstanceName.ToString();
                string target = srv.Target.ToString();
                bool known;
                lock (gate)
                {
                    CollectAddresses(records, addresses);
                    instances[name] = (target, srv.Port, txt);
                    known = addresses.ContainsKey(target);
                }
                // Adresse absente de cette réponse : on la demande explicitement (elle arrivera par AnswerReceived).
                if (!known) mdns.SendQuery(srv.Target, type: DnsType.A);
            }
            catch { /* annonce mal formée : ignorée */ }
        };

        mdns.Start();
        sd.QueryServiceInstances("_wahoo-fitness-tnp._tcp");
        try { await Task.Delay(duration, ct); } catch (OperationCanceledException) { }
        lock (gate)
            return [.. instances
                .Where(i => addresses.ContainsKey(i.Value.Target))
                .Select(i => new DiscoveredTrainer(i.Key, addresses[i.Value.Target].ToString(), i.Value.Port, i.Value.Txt))];
    }

    private static void CollectAddresses(IEnumerable<ResourceRecord> records, Dictionary<string, IPAddress> addresses)
    {
        foreach (var a in records.OfType<AddressRecord>())
            if (a.Address.AddressFamily == AddressFamily.InterNetwork) addresses[a.Name.ToString()] = a.Address;
    }
}
