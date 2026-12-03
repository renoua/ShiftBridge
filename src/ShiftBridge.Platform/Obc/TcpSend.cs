using System.Net;
using System.Net.Sockets;

namespace ShiftBridge.Platform.Obc;

/// <summary>
/// Écriture TCP bornée dans le temps. Un client dont le tampon de réception est plein (appli figée, Wi-Fi coupé sans
/// fermeture) bloquerait sinon l'écriture indéfiniment : les écritures d'un transport sont sérialisées, et la boucle d'envoi des
/// boutons est unique, donc plus aucune touche ne partirait vers aucune appli.
/// </summary>
internal static class TcpSend
{
    public static TimeSpan WriteTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Écrit <paramref name="data"/> ; au-delà du délai, appelle <paramref name="drop"/> (le message est peut-être à moitié parti : le flux est inutilisable).</summary>
    public static async Task WriteAsync(NetworkStream stream, byte[] data, Action drop)
    {
        using var cts = new CancellationTokenSource(WriteTimeout);
        try { await stream.WriteAsync(data, cts.Token); }
        // L'annulation d'une écriture en cours remonte selon la plateforme en OperationCanceledException, IOException ou
        // SocketException : dans tous les cas où NOTRE délai a expiré, le flux est inutilisable.
        catch (Exception ex) when (cts.IsCancellationRequested && ex is OperationCanceledException or IOException or SocketException)
        {
            drop();
        }
    }
}

/// <summary>
/// Attente de la connexion suivante d'un serveur TCP. Avant, toute exception arrêtait l'écoute pour de bon (alors que mDNS
/// continuait d'annoncer le serveur) : une erreur passagère (connexion réinitialisée pendant la poignée de main…) est
/// maintenant journalisée et l'écoute continue ; seuls l'arrêt du serveur et l'annulation y mettent fin.
/// </summary>
internal static class TcpAccept
{
    /// <summary>
    /// Clients simultanés au plus par serveur : une appli d'entraînement en ouvre un ou deux ; au-delà, c'est une machine du
    /// réseau qui insiste (Wi-Fi public…) et chaque connexion coûte une boucle de lecture.
    /// </summary>
    public const int MaxClients = 4;

    /// <summary>
    /// Écouteur démarré en IPv4 ET IPv6. Sur Mac, Bonjour annonce aussi des adresses IPv6 : une appli qui les essaie était
    /// refusée par une écoute IPv4 seule. Repli sur IPv4 si la machine n'a pas d'IPv6. Un port occupé lève
    /// <see cref="SocketException"/> : l'appelant passe au suivant.
    /// </summary>
    public static TcpListener Listen(int port)
    {
        // macOS accepte la double pile sur un port qu'un autre programme tient en IPv4 (qui recevrait alors les connexions
        // IPv4) : le port est donc d'abord essayé en IPv4 seule, ce qui lève s'il est occupé.
        var probe = new TcpListener(IPAddress.Any, port);
        try { probe.Start(); }
        finally { probe.Stop(); }

        TcpListener? dual = null;
        try
        {
            dual = new TcpListener(IPAddress.IPv6Any, port);
            dual.Server.DualMode = true;
            // Windows laisserait sinon la double pile partager un port qu'un autre programme tient en IPv4.
            if (OperatingSystem.IsWindows()) dual.ExclusiveAddressUse = true;
            dual.Start();
            return dual;
        }
        catch (Exception ex) when (ex is NotSupportedException
            || ex is SocketException { SocketErrorCode: SocketError.AddressFamilyNotSupported or SocketError.ProtocolNotSupported
                or SocketError.AddressNotAvailable })
        {
            dual?.Stop();
        }
        catch
        {
            dual?.Stop();
            throw;
        }
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        return listener;
    }

    /// <summary>Adresse du client pour le journal (une adresse IPv4 reçue en double pile est rendue en IPv4).</summary>
    public static string Who(TcpClient tcp)
    {
        try
        {
            if (tcp.Client.RemoteEndPoint is not IPEndPoint end) return "?";
            return (end.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(end.Address.MapToIPv4(), end.Port) : end).ToString();
        }
        catch { return "?"; }
    }

    /// <summary>Ferme une connexion refusée parce que le serveur a déjà <see cref="MaxClients"/> clients.</summary>
    public static void Refuse(TcpClient tcp, Action<string>? log)
    {
        log?.Invoke($"Connexion de {Who(tcp)} refusée : déjà {MaxClients} clients connectés.");
        try { tcp.Dispose(); } catch { }
    }

    /// <returns>Le client accepté, ou null quand l'écoute doit s'arrêter.</returns>
    public static async Task<TcpClient?> NextAsync(TcpListener listener, CancellationToken ct, Action<string>? log)
    {
        while (!ct.IsCancellationRequested)
        {
            try { return await listener.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { return null; }
            catch (ObjectDisposedException) { return null; }
            catch (InvalidOperationException) { return null; } // écouteur arrêté
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.OperationAborted or SocketError.Interrupted
                                                 or SocketError.NotSocket or SocketError.Shutdown) { return null; }
            catch (Exception ex)
            {
                log?.Invoke($"Connexion entrante refusée ({ex.Message}) : l'écoute continue.");
                try { await Task.Delay(200, ct); } catch (OperationCanceledException) { return null; }
            }
        }
        return null;
    }
}
