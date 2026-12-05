using System.Text.RegularExpressions;

namespace HeadsetPilot.Core;

/// <summary>Retire adresses Bluetooth et noms d'appareils d'un journal destiné à être partagé.</summary>
public static class LogMask
{
    private static readonly Regex Address = new(@"(?<![0-9A-Fa-f])(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}(?![0-9A-Fa-f])");

    // Paquets dont le contenu porte une adresse ou un nom : [1.2] nom, [4.x] appareils mémorisés.
    private static readonly Regex Payload = new(@"(\[(?:1\.2|4\.1|4\.2|4\.4|4\.5)\] [A-Z]+ )[0-9a-f]+");

    public static string Mask(string text, IEnumerable<string?> names)
    {
        // Les heures (12:34:56) n'ont que trois groupes et ne sont pas touchées.
        text = Address.Replace(text, "xx:xx:xx:xx:xx:xx");
        text = Payload.Replace(text, "$1" + Loc.T("(masqué)", "(hidden)"));
        foreach (var name in names.Where(n => n is { Length: >= 3 }).Distinct().OrderByDescending(n => n!.Length))
            text = text.Replace(name!, Loc.T("(appareil)", "(device)"));
        return text;
    }
}
