using System.Net.Sockets;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Presentation;

/// <summary>
/// Traduit les erreurs techniques de connexion (socket, délai, permission) en consignes : l'utilisateur sait quoi faire au lieu
/// de lire « Connection refused ». Les messages déjà rédigés pour lui (Err_*) passent tels quels.
/// </summary>
public static class FriendlyErrors
{
    public static string ForTrainer(Exception ex) => Unwrap(ex) switch
    {
        SocketException => Strings.Err_TrainerUnreachable,
        TimeoutException or OperationCanceledException => Strings.Err_TrainerTimeout,
        UnauthorizedAccessException => Strings.Err_BtPermission,
        var e => e.Message,
    };

    public static string ForHeartRate(Exception ex) => Unwrap(ex) switch
    {
        TimeoutException or OperationCanceledException => Strings.Err_HrTimeout,
        UnauthorizedAccessException => Strings.Err_BtPermission,
        var e => e.Message,
    };

    private static Exception Unwrap(Exception ex)
    {
        while (ex is AggregateException { InnerExceptions.Count: 1 } a) ex = a.InnerExceptions[0];
        // Une IOException qui enveloppe une erreur de socket (flux réseau) est une erreur de socket.
        if (ex is IOException { InnerException: SocketException s }) return s;
        return ex;
    }
}
