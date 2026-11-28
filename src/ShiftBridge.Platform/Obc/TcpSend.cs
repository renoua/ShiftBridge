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

    /// <summary>Ferme une connexion refusée parce que le serveur a déjà <see cref="MaxClients"/> clients.</summary>
    public static void Refuse(TcpClient tcp, Action<string>? log)
    {
        string who = "?";
        try { who = tcp.Client.RemoteEndPoint?.ToString() ?? "?"; } catch { }
        log?.Invoke($"Connexion de {who} refusée : déjà {MaxClients} clients connectés.");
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
