namespace HeadsetPilot.Core;

/// <summary>Langue de l'interface : les deux textes sont écrits côte à côte, aucune clé ne peut manquer.</summary>
public static class Loc
{
    /// <summary>"fr" ou "en". Fixée au démarrage ; un changement s'applique au redémarrage.</summary>
    public static string Language { get; set; } = "fr";

    /// <summary>Le choix de l'utilisateur, sinon la langue de Windows (français ou, à défaut, anglais).</summary>
    public static string Resolve(string? chosen, string systemCulture) =>
        chosen is "fr" or "en" ? chosen
        : systemCulture.StartsWith("fr", StringComparison.OrdinalIgnoreCase) ? "fr" : "en";

    public static string T(string fr, string en) => Language == "en" ? en : fr;
}
