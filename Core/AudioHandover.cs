using HeadsetPilot.Bmap;

namespace HeadsetPilot.Core;

/// <summary>Envoi du son vers un autre appareil, sans dépendance Windows pour être testable.</summary>
public static class AudioHandover
{
    /// <summary>
    /// « Envoyé ailleurs » est posé avant la commande, pour qu'une coupure pendant la bascule ne reprenne pas le casque.
    /// L'état précédent n'est rétabli que si l'appareil refuse explicitement [4.1] : sans réponse, la bascule a pu réussir.
    /// Cible déjà connectée (multipoint) : ce PC ne perd pas le casque, la reconnexion reste telle quelle.
    /// </summary>
    /// <summary>Le casque tient deux appareils au plus : en demander un troisième peut lui faire lâcher ce PC.</summary>
    public static bool MayDropADevice(int connectedCount, bool targetConnected) => connectedCount >= 2 && !targetConnected;

    public static async Task SendAsync(bool sentAway, bool targetAlreadyConnected, Action<bool> setSentAway, Func<Task> send)
    {
        if (targetAlreadyConnected) { await send(); return; }
        setSentAway(true);
        try { await send(); }
        catch (BmapException ex) when (ex.Response is { FBlock: 4, Function: 1, Op: BmapOp.Error })
        {
            setSentAway(sentAway);
            throw;
        }
    }
}
