using HeadsetPilot.Core;
using System.Text;

namespace HeadsetPilot.Bmap;

/// <summary>Source audio mémorisée par le casque (téléphone, ordinateur...).</summary>
public sealed record PairedSource(byte[] Mac, string Name, SourceStatus Status)
{
    public string MacText => string.Join(":", Mac.Select(b => b.ToString("X2")));
    public bool IsConnected => Status is SourceStatus.Connected or SourceStatus.ThisLink;
}

public enum SourceStatus : byte
{
    Disconnected = 0,
    Connected = 1,
    ThisLink = 3, // l'appareil qui porte la liaison de contrôle (donc ce PC)
}

public sealed record BatteryPart(string Label, int Level);

/// <summary>Niveaux de réduction de bruit du QC35 (fonction [1.6], "ANR").</summary>
public enum AnrLevel : byte
{
    Off = 0,
    High = 1,
    Wind = 2,
    Low = 3,
}

/// <summary>
/// Vue haut niveau d'un casque Bose. L'approche est volontairement
/// "par capacité" : chaque fonction est interrogée en lecture (GET, sans risque)
/// et l'interface n'affiche que ce que le casque a accepté.
/// Adresses BMAP issues des projets open source bosectl (aaronsb) et based-connect (Denton-L).
/// </summary>
public sealed class BoseHeadset
{
    private readonly BmapClient _client;

    public BoseHeadset(BmapClient client) => _client = client;

    // --- État lu ---------------------------------------------------------
    public string? Name { get; private set; }
    public string? Firmware { get; private set; }
    public int? ProductId { get; private set; }
    public string? ModelName => ProductId is int pid && Models.TryGetValue(pid, out var m) ? m : null;
    public int? Battery { get; private set; }
    public IReadOnlyList<BatteryPart> BatteryParts { get; private set; } = Array.Empty<BatteryPart>();
    public AnrLevel? Anr { get; private set; }
    public byte? CncSteps { get; private set; }
    public byte? CncStep { get; private set; }
    public byte[]? AudioSettings { get; private set; } // [31.10] : cnc, autoCnc, spatial, wind, anc
    public int? CurrentMode { get; private set; }
    public int? AutoOffMinutes { get; private set; }
    public bool? VoicePromptsEnabled { get; private set; }
    public int VoicePromptLanguage { get; private set; }
    public bool? Multipoint { get; private set; }
    public (sbyte Min, sbyte Max, sbyte Value)[]? Eq { get; private set; }
    public IReadOnlyList<PairedSource> Sources { get; private set; } = Array.Empty<PairedSource>();

    public bool HasAnr => Anr.HasValue;
    public bool HasCnc => CncSteps.HasValue && !HasAnr;
    public bool HasModes => CurrentMode.HasValue;
    public bool HasSources => Sources.Count > 0;

    public event Action? Changed;

    /// <summary>Identifiants produit Bose (registre BoseProductId, repris du catalogue de bosectl).</summary>
    public static readonly Dictionary<int, string> Models = new()
    {
        [0x400C] = Loc.T("QuietComfort 35 (1re génération)", "QuietComfort 35 (1st gen)"),
        [0x4020] = "QuietComfort 35 II",
        [0x4024] = "Noise Cancelling Headphones 700",
        [0x4039] = "QuietComfort 45",
        [0x4066] = "QuietComfort Ultra Headphones",
        [0x4075] = "QuietComfort Headphones",
        [0x4082] = Loc.T("QuietComfort Ultra Headphones (2e génération)", "QuietComfort Ultra Headphones (2nd gen)"),
        [0x4083] = Loc.T("QuietComfort Headphones (2e génération)", "QuietComfort Headphones (2nd gen)"),
        [0x4012] = "SoundSport",
        [0x4013] = "SoundSport Pulse",
        [0x4014] = "QuietControl 30",
        [0x4018] = "SoundSport Free",
        [0x402D] = "Sport Earbuds",
        [0x402F] = "QuietComfort Earbuds",
        [0x403A] = "Sport Open Earbuds",
        [0x4062] = Loc.T("QuietComfort Ultra Earbuds (2e génération)", "QuietComfort Ultra Earbuds (2nd gen)"),
        [0x4064] = "QuietComfort Earbuds II",
        [0x4068] = "Ultra Open Earbuds",
        [0x4072] = "QuietComfort Ultra Earbuds",
    };

    public static readonly int[] AutoOffChoices = { 0, 5, 20, 40, 60, 180 };

    public static readonly Dictionary<int, string> VoiceLanguages = new()
    {
        [0] = Loc.T("Anglais (UK)", "English (UK)"), [1] = Loc.T("Anglais (US)", "English (US)"), [2] = Loc.T("Français", "French"), [3] = Loc.T("Italien", "Italian"), [4] = Loc.T("Allemand", "German"),
        [5] = Loc.T("Espagnol (EU)", "Spanish (EU)"), [6] = Loc.T("Espagnol (MX)", "Spanish (MX)"), [7] = Loc.T("Portugais (BR)", "Portuguese (BR)"), [8] = "Mandarin",
        [9] = Loc.T("Coréen", "Korean"), [10] = Loc.T("Russe", "Russian"), [11] = Loc.T("Polonais", "Polish"), [12] = Loc.T("Hébreu", "Hebrew"), [13] = Loc.T("Turc", "Turkish"),
        [14] = Loc.T("Néerlandais", "Dutch"), [15] = Loc.T("Japonais", "Japanese"), [16] = Loc.T("Cantonais", "Cantonese"), [17] = Loc.T("Arabe", "Arabic"), [18] = Loc.T("Suédois", "Swedish"),
        [19] = Loc.T("Danois", "Danish"), [20] = Loc.T("Norvégien", "Norwegian"), [21] = Loc.T("Finnois", "Finnish"), [22] = "Hindi",
    };

    /// <summary>
    /// Paquet d'initialisation GET [0.1]. Le QC35 et le QC45 ne répondent à rien tant qu'il n'est pas reçu ;
    /// les autres modèles l'ignorent sans dommage.
    /// </summary>
    public async Task InitAsync()
    {
        try { await _client.GetAsync(0, 1, timeoutMs: 2500); }
        catch (BmapException) { /* certains modèles ne répondent pas, ce n'est pas bloquant */ }
    }

    public void AttachNotifications() => _client.Notification += OnNotification;

    private void OnNotification(BmapPacket p)
    {
        if (p.Op != BmapOp.Status && p.Op != BmapOp.Result) return;
        bool changed = Apply(p);
        if (changed) Changed?.Invoke();
    }

    /// <summary>Applique un paquet STATUS/RESULT à l'état. Retourne vrai si l'état a changé.</summary>
    public bool Apply(BmapPacket p)
    {
        var d = p.Payload;
        switch ((p.FBlock, p.Function))
        {
            case (0, 3):
                if (d.Length >= 2) ProductId = (d[0] << 8) | d[1];
                return true;
            case (0, 5):
                Firmware = Encoding.ASCII.GetString(d).TrimEnd('\0');
                return true;
            case (1, 2):
                if (d.Length >= 1) Name = Encoding.UTF8.GetString(d, 1, d.Length - 1).TrimEnd('\0');
                return true;
            case (1, 3):
                if (d.Length >= 1)
                {
                    VoicePromptsEnabled = ((d[0] >> 5) & 1) == 1;
                    VoicePromptLanguage = d[0] & 0x1F;
                }
                return true;
            case (1, 4):
                if (d.Length >= 1) AutoOffMinutes = d[0];
                return true;
            case (1, 5):
                if (d.Length >= 2) { CncSteps = d[0]; CncStep = d[1]; }
                return true;
            case (1, 6):
                if (d.Length >= 1 && d[0] <= 3) Anr = (AnrLevel)d[0];
                return true;
            case (1, 7):
                ParseEq(d);
                return true;
            case (1, 10):
                if (d.Length >= 1) Multipoint = (d[0] & 1) == 1;
                return true;
            case (2, 2):
                ParseBattery(d);
                return true;
            case (31, 3):
                if (d.Length >= 1 && p.Op == BmapOp.Status) CurrentMode = d[0];
                return true;
            case (31, 10):
                if (d.Length >= 5) AudioSettings = d[..5];
                return true;
        }
        return false;
    }

    private void ParseBattery(byte[] d)
    {
        if (d.Length == 0) return;
        if (d.Length < 4 || d.Length % 4 != 0)
        {
            Battery = d[0] <= 100 ? d[0] : null;
            BatteryParts = Array.Empty<BatteryPart>();
            return;
        }
        // Écouteurs : enregistrements de 4 octets [niveau, ?, ?, composant]
        var parts = new List<BatteryPart>();
        int? combined = null;
        var levels = new Dictionary<int, int>();
        for (int i = 0; i + 3 < d.Length; i += 4)
        {
            int level = d[i], id = d[i + 3];
            if (level > 100) continue;
            levels[id] = level;
            if (id == 4) combined = level;
        }
        if (levels.TryGetValue(2, out var left)) parts.Add(new BatteryPart(Loc.T("Gauche", "Left"), left));
        if (levels.TryGetValue(1, out var right)) parts.Add(new BatteryPart(Loc.T("Droite", "Right"), right));
        if (levels.TryGetValue(3, out var box)) parts.Add(new BatteryPart(Loc.T("Boîtier", "Case"), box));
        BatteryParts = parts;
        if (combined.HasValue) Battery = combined;
        else if (levels.Count > 0)
        {
            var buds = levels.Where(kv => kv.Key is 1 or 2).Select(kv => kv.Value).ToList();
            Battery = buds.Count > 0 ? buds.Min() : levels.Values.Min();
        }
    }

    private void ParseEq(byte[] d)
    {
        var bands = new List<(sbyte, sbyte, sbyte)>();
        var ordered = new SortedDictionary<int, (sbyte, sbyte, sbyte)>();
        for (int i = 0; i + 3 < d.Length; i += 4)
        {
            sbyte a = (sbyte)d[i], b = (sbyte)d[i + 1];
            sbyte min = Math.Min(a, b), max = Math.Max(a, b);
            ordered[d[i + 3]] = (min, max, Math.Clamp((sbyte)d[i + 2], min, max));
        }
        foreach (var kv in ordered) bands.Add(kv.Value);
        Eq = bands.Count > 0 ? bands.ToArray() : null;
    }

    private async Task<bool> TryGetAsync(byte fblock, byte func, byte[]? payload = null)
    {
        try
        {
            var r = await _client.RequestAsync(fblock, func, BmapOp.Get, payload, 1500, throwOnError: false);
            if (r.Op == BmapOp.Error) return false;
            Apply(r);
            return true;
        }
        catch (BmapException) { return false; }
    }

    /// <summary>Lit tout ce que le casque veut bien donner. Uniquement des lectures.</summary>
    public async Task RefreshAsync()
    {
        await TryGetAsync(1, 2);   // nom
        await TryGetAsync(0, 3);   // identifiant produit (modèle exact)
        await TryGetAsync(0, 5);   // firmware
        await TryGetAsync(2, 2);   // batterie
        await TryGetAsync(1, 6);   // ANR (QC35)
        if (!HasAnr)
        {
            await TryGetAsync(1, 5);   // CNC 0-10
            await TryGetAsync(31, 10); // réglages audio (QC Ultra 2...)
            await TryGetAsync(31, 3);  // mode courant (Quiet / Aware)
            await TryGetAsync(1, 7);   // égaliseur
            await TryGetAsync(1, 10);  // multipoint
        }
        await TryGetAsync(1, 3);   // annonces vocales
        await TryGetAsync(1, 4);   // arrêt automatique
        await RefreshSourcesAsync();
        Changed?.Invoke();
    }

    public async Task RefreshBatteryAsync()
    {
        if (await TryGetAsync(2, 2)) Changed?.Invoke();
    }

    /// <summary>Liste des appareils mémorisés par le casque ([4.4] puis [4.5] pour chacun).</summary>
    public async Task RefreshSourcesAsync()
    {
        try
        {
            var r = await _client.RequestAsync(4, 4, BmapOp.Get, null, 1500, throwOnError: false);
            if (r.Op == BmapOp.Error) { Sources = Array.Empty<PairedSource>(); return; }
            var macs = ParseSourceList(r.Payload);
            var list = new List<PairedSource>();
            foreach (var mac in macs)
            {
                var info = await _client.RequestAsync(4, 5, BmapOp.Get, mac, 1500, throwOnError: false);
                list.Add(ParseSourceInfo(mac, info));
            }
            Sources = list;
        }
        catch (BmapException) { }
    }

    /// <summary>Payload [4.4] : [indicateur de connexions, mac1(6), mac2(6), ...].</summary>
    public static List<byte[]> ParseSourceList(byte[] payload)
    {
        var macs = new List<byte[]>();
        for (int i = 1; i + 6 <= payload.Length; i += 6) macs.Add(payload[i..(i + 6)]);
        return macs;
    }

    /// <summary>Payload [4.5] : [mac(6), statut, ?, ?, nom...].</summary>
    public static PairedSource ParseSourceInfo(byte[] mac, BmapPacket info)
    {
        if (info.Op == BmapOp.Error || info.Payload.Length < 7)
            return new PairedSource(mac, Loc.T("(inconnu)", "(unknown)"), SourceStatus.Disconnected);
        var d = info.Payload;
        var status = (SourceStatus)d[6];
        string name = d.Length > 9 ? Encoding.UTF8.GetString(d, 9, d.Length - 9).TrimEnd('\0') : Loc.T("(sans nom)", "(unnamed)");
        if (string.IsNullOrWhiteSpace(name)) name = Loc.T("(sans nom)", "(unnamed)");
        return new PairedSource(mac, name, status);
    }

    // --- Commandes ---------------------------------------------------------

    public async Task SetAnrAsync(AnrLevel level)
    {
        var r = await _client.SetGetAsync(1, 6, new[] { (byte)level });
        Apply(r);
        Anr = level;
        Changed?.Invoke();
    }

    /// <summary>
    /// Niveau de réduction de bruit "affiché" (0 = aucune, max = maximale).
    /// Côté protocole l'échelle est inversée : le pas 0 est le plus isolant.
    /// </summary>
    public int? CncDisplayLevel => CncSteps.HasValue && CncStep.HasValue ? CncSteps.Value - 1 - CncStep.Value : null;
    public int CncDisplayMax => CncSteps.HasValue ? CncSteps.Value - 1 : 10;

    public async Task SetCncDisplayLevelAsync(int displayLevel)
    {
        int max = CncDisplayMax;
        byte step = (byte)Math.Clamp(max - displayLevel, 0, max);
        if (AudioSettings != null)
        {
            var payload = (byte[])AudioSettings.Clone();
            payload[0] = step;
            var r = await _client.SetGetAsync(31, 10, payload);
            Apply(r);
            AudioSettings = payload;
        }
        else
        {
            var r = await _client.SetGetAsync(1, 5, new[] { step, (byte)1 });
            Apply(r);
        }
        CncStep = step;
        Changed?.Invoke();
    }

    /// <summary>Mode d'écoute : 0 = Quiet, 1 = Aware (modèles récents).</summary>
    public async Task SetModeAsync(int index)
    {
        await _client.StartAsync(31, 3, new[] { (byte)index, (byte)0 });
        CurrentMode = index;
        Changed?.Invoke();
    }

    public async Task SetAutoOffAsync(int minutes)
    {
        var r = await _client.SetGetAsync(1, 4, new[] { (byte)minutes });
        Apply(r);
        AutoOffMinutes = minutes;
        Changed?.Invoke();
    }

    public async Task SetVoicePromptsAsync(bool enabled, int language)
    {
        byte b = (byte)(((enabled ? 1 : 0) << 5) | (language & 0x1F));
        var r = await _client.SetGetAsync(1, 3, new[] { b });
        Apply(r);
        VoicePromptsEnabled = enabled;
        VoicePromptLanguage = language;
        Changed?.Invoke();
    }

    public async Task SetNameAsync(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name.Trim());
        if (bytes.Length == 0) throw new ArgumentException(Loc.T("Le nom ne peut pas être vide.", "The name cannot be empty."));
        if (bytes.Length > 31) bytes = bytes[..31];
        var r = await _client.SetGetAsync(1, 2, bytes);
        Apply(r);
        Name = Encoding.UTF8.GetString(bytes);
        Changed?.Invoke();
    }

    public async Task SetMultipointAsync(bool enabled)
    {
        var r = await _client.SetGetAsync(1, 10, new[] { (byte)(enabled ? 1 : 0) });
        Apply(r);
        Multipoint = enabled;
        Changed?.Invoke();
    }

    public async Task SetEqBandAsync(int band, int value)
    {
        var r = await _client.SetGetAsync(1, 7, new[] { unchecked((byte)(sbyte)value), (byte)band });
        Apply(r);
        Changed?.Invoke();
    }

    /// <summary>Active ou coupe le mode appairage du casque ([4.8] START).</summary>
    public Task SetPairingModeAsync(bool on) => _client.StartAsync(4, 8, new[] { (byte)(on ? 1 : 0) });

    /// <summary>Demande au casque de se connecter (audio) à une source mémorisée ([4.1] START).</summary>
    public async Task ConnectSourceAsync(byte[] mac)
    {
        var payload = new byte[7];
        payload[0] = 0x00;
        mac.CopyTo(payload, 1);
        await _client.StartAsync(4, 1, payload, timeoutMs: 8000);
        await RefreshSourcesAsync();
        Changed?.Invoke();
    }

    /// <summary>Demande au casque de se déconnecter d'une source ([4.2] START).</summary>
    public async Task DisconnectSourceAsync(byte[] mac)
    {
        await _client.StartAsync(4, 2, mac, timeoutMs: 5000);
        await RefreshSourcesAsync();
        Changed?.Invoke();
    }

    /// <summary>
    /// Retrouve l'entrée correspondant à une adresse Bluetooth Windows (ulong, 48 bits).
    /// On compare dans les deux ordres d'octets par prudence.
    /// </summary>
    public PairedSource? FindSource(ulong address)
    {
        var be = new byte[6];
        for (int i = 0; i < 6; i++) be[i] = (byte)(address >> (8 * (5 - i)));
        var le = be.Reverse().ToArray();
        return Sources.FirstOrDefault(s => s.Mac.SequenceEqual(be))
            ?? Sources.FirstOrDefault(s => s.Mac.SequenceEqual(le));
    }

    /// <summary>Lectures brutes pour le diagnostic (GET uniquement, aucune écriture).</summary>
    public async Task<string> DumpAsync()
    {
        var sb = new StringBuilder();
        (byte, byte)[] probes =
        {
            (0, 1), (0, 2), (0, 3), (0, 5), (1, 2), (1, 3), (1, 4), (1, 5), (1, 6), (1, 7),
            (1, 9), (1, 10), (1, 11), (2, 2), (4, 4), (5, 1), (31, 3), (31, 10),
        };
        foreach (var (fb, fn) in probes)
        {
            try
            {
                var r = await _client.RequestAsync(fb, fn, BmapOp.Get, null, 1500, throwOnError: false);
                sb.AppendLine(r.ToString());
            }
            catch (BmapException ex) { sb.AppendLine($"[{fb}.{fn}] {ex.Message}"); }
        }
        return sb.ToString();
    }
}
