using System.Collections.Concurrent;
using System.Text;
using HeadsetPilot.Bmap;
using HeadsetPilot.Core;

// Banc de test du cœur BMAP contre un QC35 simulé.
int failures = 0;
void Check(bool cond, string what)
{
    Console.WriteLine((cond ? "OK    " : "ECHEC ") + what);
    if (!cond) failures++;
}

// 1. Encodage / décodage
var pkt = new BmapPacket(1, 6, BmapOp.SetGet, new byte[] { 3 });
Check(Convert.ToHexString(pkt.ToBytes()) == "01060201" + "03", "encodage SETGET [1.6] = 01 06 02 01 03");
var parsed = new List<BmapPacket>();
var raw = Convert.FromHexString("FF550200EE10" + "02020301" + "50" + "0106");
int used = BmapPacket.ParseStream(raw, parsed);
Check(parsed.Count == 1 && parsed[0].FBlock == 2 && parsed[0].Payload[0] == 80, "resynchronisation après la balise ff 55 02 00 ee 10");
Check(raw.Length - used == 2, "paquet incomplet conservé pour la lecture suivante");

// 2. Session complète avec le simulateur
var sim = new SimulatedQc35();
using var client = new BmapClient(sim.ClientStream);
var logs = new List<string>();
client.Log += logs.Add;
var h = new BoseHeadset(client);
h.AttachNotifications();
await h.InitAsync();
await h.RefreshAsync();

Check(h.Name == "Mon QC35", $"nom lu : {h.Name}");
Check(h.ModelName == "QuietComfort 35 II", $"modèle identifié : {h.ModelName}");
Check(h.Firmware == "4.8.1", $"firmware lu : {h.Firmware}");
Check(h.Battery == 80, $"batterie lue : {h.Battery}");
Check(h.HasAnr && h.Anr == AnrLevel.High, $"ANR lu : {h.Anr}");
Check(!h.HasCnc && !h.HasModes, "pas de curseur CNC ni de modes sur QC35");
Check(h.AutoOffMinutes == 20, $"arrêt auto : {h.AutoOffMinutes}");
Check(h.VoicePromptsEnabled == true && h.VoicePromptLanguage == 2, "annonces vocales activées en français");
Check(h.Sources.Count == 2, $"2 sources mémorisées : {string.Join(", ", h.Sources.Select(s => s.Name + "/" + s.Status))}");

await h.SetAnrAsync(AnrLevel.Low);
Check(sim.Anr == 3 && h.Anr == AnrLevel.Low, "passage en réduction faible");
await h.SetAutoOffAsync(60);
Check(sim.AutoOff == 60, "arrêt auto réglé sur 60 min");
await h.SetNameAsync("Casque test");
Check(sim.Name == "Casque test" && h.Name == "Casque test", "renommage");
await h.SetVoicePromptsAsync(false, 2);
Check(sim.Prompts == 0x02, "annonces vocales coupées, langue conservée");

// Bascule vers un autre appareil : [4.1] ne renvoie qu'un PROCESSING
var mac = h.Sources.First(s => s.Name == "Portable");
var sw = System.Diagnostics.Stopwatch.StartNew();
await h.ConnectSourceAsync(mac.Mac);
Check(sw.ElapsedMilliseconds < 2000, $"bascule vers l'autre appareil acquittée rapidement ({sw.ElapsedMilliseconds} ms)");
Check(sim.LastConnectedMac == mac.MacText, "commande [4.1] envoyée avec la bonne adresse");

// Recherche de ce PC par son adresse Windows (ulong)
var pc = h.FindSource(0x001A7DDA7113UL);
Check(pc?.Name == "PC-TEST", "ce PC retrouvé par son adresse Bluetooth Windows");

// Appui sur le bouton du casque : STATUS non sollicité
bool changed = false;
h.Changed += () => changed = true;
sim.PushUnsolicited(new BmapPacket(1, 6, BmapOp.Status, new byte[] { 0, 0x0b }));
await Task.Delay(200);
Check(changed && h.Anr == AnrLevel.Off, "notification du bouton du casque prise en compte");

// Délai sans réponse
try { await client.GetAsync(9, 9, timeoutMs: 300); Check(false, "délai dépassé détecté"); }
catch (BmapException) { Check(true, "délai dépassé détecté"); }

// Écouteurs : batterie par composant
var eb = new BoseHeadset(client);
eb.Apply(new BmapPacket(2, 2, BmapOp.Status, Convert.FromHexString("3cffff01" + "37ffff02" + "50ffff03")));
Check(eb.Battery == 55 && eb.BatteryParts.Count == 3, $"écouteurs : niveau global {eb.Battery}, {string.Join(", ", eb.BatteryParts)}");
eb.Apply(new BmapPacket(1, 5, BmapOp.Status, new byte[] { 0x0b, 0x00, 0x01 }));
Check(eb.HasCnc && eb.CncDisplayLevel == 10 && eb.CncDisplayMax == 10, "CNC : pas 0 affiché comme réduction maximale (10)");

// Règles de reconnexion
Check(ReconnectPolicy.MayCallDevice(autoReconnect: true, paused: false, userDisconnected: false, sentAway: false), "appel automatique autorisé par défaut");
Check(!ReconnectPolicy.MayCallDevice(false, false, false, false), "pas d'appel si la reconnexion auto est décochée");
Check(!ReconnectPolicy.MayCallDevice(true, true, false, false), "pas d'appel si la reconnexion est suspendue");
Check(!ReconnectPolicy.MayCallDevice(true, false, true, false), "pas d'appel après « Déconnecter ce PC »");
Check(!ReconnectPolicy.MayCallDevice(true, false, false, true), "pas d'appel après un envoi vers un autre appareil");
Check(ReconnectPolicy.MayPullAudio(forceAudio: true, autoReconnect: true, paused: false, userDisconnected: false, sentAway: false), "reprise du son autorisée par défaut");
Check(!ReconnectPolicy.MayPullAudio(true, true, true, false, false), "pas de reprise du son si suspendu");
Check(!ReconnectPolicy.MayPullAudio(true, false, false, false, false), "pas de reprise du son si reconnexion auto décochée");
Check(!ReconnectPolicy.MayPullAudio(false, true, false, false, false), "pas de reprise du son si l'option est décochée");
Check(ReconnectPolicy.Describe(userDisconnected: false, paused: false, sentAway: false, calling: true) == "non relié, reconnexion automatique en cours", "statut : appel en cours");
Check(ReconnectPolicy.Describe(false, false, false, false) == "non relié", "statut : n'annonce pas une reconnexion qui ne tourne pas");
Check(ReconnectPolicy.Describe(false, true, false, true) == "non relié, reconnexion automatique suspendue", "statut : suspendue");
Check(ReconnectPolicy.Describe(true, false, false, false) == "déconnecté à ta demande", "statut : déconnexion volontaire");

// Bascule du son : un refus de l'appareil ne doit pas laisser la reconnexion en veille
async Task<bool> SentAwayAfter(bool before, Exception? failure, bool targetConnected = false)
{
    bool value = before;
    try { await AudioHandover.SendAsync(before, targetConnected, v => value = v, () => failure == null ? Task.CompletedTask : Task.FromException(failure)); }
    catch (Exception ex) when (ex == failure) { }
    return value;
}
BmapException Refusal(byte fblock, byte func) => new("refus", new BmapPacket(fblock, func, BmapOp.Error, new byte[] { 4 }));
Check(await SentAwayAfter(false, null), "bascule acceptée : son noté comme envoyé ailleurs");
Check(!await SentAwayAfter(false, Refusal(4, 1)), "bascule refusée : la reconnexion n'est pas mise en veille");
Check(await SentAwayAfter(true, Refusal(4, 1)), "bascule refusée : l'état précédent est conservé");
Check(await SentAwayAfter(false, new BmapException("délai")), "sans réponse : la bascule a pu réussir, veille maintenue");
Check(await SentAwayAfter(false, Refusal(4, 4)), "erreur de relecture après la bascule : veille maintenue");

// Canal direct : essayé en premier seulement sur l'appareil où il a marché
Check(DirectChannelMemory.TryFirst("casque-A", "casque-A"), "canal direct retenu : essayé en premier");
Check(!DirectChannelMemory.TryFirst("casque-A", "casque-B"), "canal direct retenu pour un autre appareil : ordre habituel");
Check(!DirectChannelMemory.TryFirst(null, "casque-A"), "rien de retenu : ordre habituel");
Check(!DirectChannelMemory.TryFirst(null, null), "aucun appareil : ordre habituel");

Check(!await SentAwayAfter(false, null, targetConnected: true), "multipoint, cible déjà connectée : pas de mise en veille");
Check(!await SentAwayAfter(false, new BmapException("délai"), targetConnected: true), "multipoint sans réponse : pas de mise en veille");
Check(await SentAwayAfter(true, null, targetConnected: true), "cible déjà connectée : une veille existante est conservée");

// Reprise du contrôle quand Windows signale l'appareil de retour
Check(ControlRetry.DelaysSeconds.Length >= 3 && ControlRetry.DelaysSeconds[0] == 0 && ControlRetry.DelaysSeconds.Skip(1).All(d => d >= 3), "reprise du contrôle : un essai immédiat puis plusieurs, espacés");
Check(ControlRetry.ShouldContinue(linked: false, userDisconnected: false, windowsConnected: true), "non relié mais présent : on réessaie");
Check(!ControlRetry.ShouldContinue(true, false, true), "déjà relié : on arrête");
Check(!ControlRetry.ShouldContinue(false, true, true), "déconnexion volontaire : on arrête");
Check(!ControlRetry.ShouldContinue(false, false, false), "reparti : on arrête");

// Avertissement avant une bascule qui peut faire lâcher un appareil
Check(AudioHandover.MayDropADevice(connectedCount: 2, targetConnected: false), "deux appareils reliés, troisième demandé : avertir");
Check(!AudioHandover.MayDropADevice(2, true), "cible déjà reliée : pas d'avertissement");
Check(!AudioHandover.MayDropADevice(1, false), "une place libre : pas d'avertissement");

// Masquage avant partage du journal
var shared = LogMask.Mask(
    "Appareil : Mon QC35\n(Bluetooth#Bluetooth00:1a:7d:da:71:13-a4:c3:f0:11:22:33#RFCOMM)\n" +
    "[4.4] STATUS 01001a7dda7113a4c3f0112233\n<- [4.5] STATUS a4c3f0112233010000506f727461626c65\n" +
    "-> [4.1] START 00001a7dda7113\n[1.2] STATUS 004d6f6e\n12:34:56 [2.2] STATUS 50\nAudio envoyé vers Portable.",
    new[] { "Mon QC35", "Portable", null, "" });
Check(!shared.Contains("00:1a:7d") && !shared.Contains("a4:c3:f0"), "adresses Bluetooth masquées");
Check(!shared.Contains("001a7dda7113") && !shared.Contains("a4c3f0112233") && !shared.Contains("004d6f6e"), "paquets contenant adresses ou noms masqués");
Check(!shared.Contains("Mon QC35") && !shared.Contains("Portable"), "noms d'appareils masqués");
Check(shared.Contains("12:34:56 [2.2] STATUS 50") && shared.Contains("[4.4] STATUS"), "heures et paquets utiles conservés");

// Égaliseur : bornes incohérentes envoyées par l'appareil
var eq = new BoseHeadset(client);
eq.Apply(new BmapPacket(1, 7, BmapOp.Status, new byte[] { 10, 246, 50, 0 }));
Check(eq.Eq is { Length: 1 } && eq.Eq[0].Min <= eq.Eq[0].Value && eq.Eq[0].Value <= eq.Eq[0].Max, "égaliseur : bornes inversées remises dans l'ordre");

// Langue de l'interface
Check(Loc.Resolve("en", "fr-FR") == "en" && Loc.Resolve("fr", "en-US") == "fr", "langue choisie prioritaire sur celle de Windows");
Check(Loc.Resolve(null, "fr-CA") == "fr" && Loc.Resolve(null, "de-DE") == "en", "sans choix : français si Windows est en français, sinon anglais");
Loc.Language = "en";
Check(ReconnectPolicy.Describe(false, false, false, true) == "not connected, automatic reconnection running", "statut traduit en anglais");
Check(LogMask.Mask("Mon QC35", new[] { "Mon QC35" }) == "(device)", "masque traduit en anglais");
Loc.Language = "fr";

Console.WriteLine(failures == 0 ? "\nTous les tests passent." : $"\n{failures} échec(s).");
return failures == 0 ? 0 : 1;

/// <summary>QC35 simulé : se tait tant qu'il n'a pas reçu GET [0.1], émet une balise parasite, fragmente ses réponses.</summary>
sealed class SimulatedQc35
{
    private readonly BlockingCollection<byte[]> _toClient = new();
    private bool _initialized;
    public int Anr = 1;
    public int AutoOff = 20;
    public string Name = "Mon QC35";
    public int Prompts = 0x22;
    public string? LastConnectedMac;
    private static readonly byte[] PcMac = Convert.FromHexString("001A7DDA7113");
    private static readonly byte[] MacMac = Convert.FromHexString("A4C3F0112233");

    public Stream ClientStream { get; }
    public SimulatedQc35() => ClientStream = new SimStream(this);

    public void PushUnsolicited(BmapPacket p) => Send(p);

    private void Send(BmapPacket p)
    {
        var b = p.ToBytes();
        int half = b.Length / 2; // fragmentation volontaire
        _toClient.Add(b[..half]);
        _toClient.Add(b[half..]);
    }

    private void Status(byte fb, byte fn, byte[] payload) => Send(new BmapPacket(fb, fn, BmapOp.Status, payload));

    private void OnReceived(byte[] data)
    {
        var list = new List<BmapPacket>();
        BmapPacket.ParseStream(data, list, responsesOnly: false);
        foreach (var p in list) Handle(p);
    }

    private void Handle(BmapPacket p)
    {
        if (!_initialized)
        {
            _toClient.Add(Convert.FromHexString("FF550200EE10"));
            if (p.FBlock == 0 && p.Function == 1 && p.Op == BmapOp.Get) { _initialized = true; Status(0, 1, Encoding.ASCII.GetBytes("1.1.0")); }
            return;
        }
        var d = p.Payload;
        switch ((p.FBlock, p.Function, p.Op))
        {
            case (0, 1, BmapOp.Get): Status(0, 1, Encoding.ASCII.GetBytes("1.1.0")); break;
            case (0, 3, BmapOp.Get): Status(0, 3, new byte[] { 0x40, 0x20, 0x02 }); break;
            case (0, 5, BmapOp.Get): Status(0, 5, Encoding.ASCII.GetBytes("4.8.1")); break;
            case (1, 2, BmapOp.Get): Status(1, 2, new byte[] { 0 }.Concat(Encoding.UTF8.GetBytes(Name)).ToArray()); break;
            case (1, 2, BmapOp.SetGet): Name = Encoding.UTF8.GetString(d); Status(1, 2, new byte[] { 0 }.Concat(d).ToArray()); break;
            case (1, 3, BmapOp.Get): Status(1, 3, new[] { (byte)Prompts, (byte)0, (byte)0xde }); break;
            case (1, 3, BmapOp.SetGet): Prompts = d[0]; Status(1, 3, new[] { (byte)Prompts }); break;
            case (1, 4, BmapOp.Get): Status(1, 4, new[] { (byte)AutoOff }); break;
            case (1, 4, BmapOp.SetGet): AutoOff = d[0]; Status(1, 4, new[] { (byte)AutoOff }); break;
            case (1, 6, BmapOp.Get): Status(1, 6, new[] { (byte)Anr, (byte)0x0b }); break;
            case (1, 6, BmapOp.SetGet): Anr = d[0]; Status(1, 6, new[] { (byte)Anr, (byte)0x0b }); break;
            case (2, 2, BmapOp.Get): Status(2, 2, new byte[] { 80 }); break;
            case (4, 4, BmapOp.Get): Status(4, 4, new byte[] { 0x03 }.Concat(PcMac).Concat(MacMac).ToArray()); break;
            case (4, 5, BmapOp.Get):
                bool isPc = d.SequenceEqual(PcMac);
                var name = Encoding.UTF8.GetBytes(isPc ? "PC-TEST" : "Portable");
                Status(4, 5, d.Concat(new byte[] { (byte)(isPc ? 3 : 1), 0, 0 }).Concat(name).ToArray());
                break;
            case (4, 1, BmapOp.Start):
                LastConnectedMac = string.Join(":", d[1..7].Select(b => b.ToString("X2")));
                Send(new BmapPacket(4, 1, BmapOp.Processing, d[1..7]));
                break;
            case (9, 9, _): break; // silence pour tester le délai
            default: Send(new BmapPacket(p.FBlock, p.Function, BmapOp.Error, new byte[] { 4 })); break;
        }
    }

    private sealed class SimStream : Stream
    {
        private readonly SimulatedQc35 _sim;
        private byte[] _current = Array.Empty<byte>();
        private int _pos;
        public SimStream(SimulatedQc35 sim) => _sim = sim;
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => 0;
        public override long Position { get => 0; set { } }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= _current.Length) { _current = _sim._toClient.Take(); _pos = 0; }
            int n = Math.Min(count, _current.Length - _pos);
            Array.Copy(_current, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pos >= _current.Length) { _current = await Task.Run(() => _sim._toClient.Take(ct), ct); _pos = 0; }
            int n = Math.Min(buffer.Length, _current.Length - _pos);
            _current.AsMemory(_pos, n).CopyTo(buffer);
            _pos += n;
            return n;
        }
        public override void Write(byte[] buffer, int offset, int count) => _sim.OnReceived(buffer[offset..(offset + count)]);
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => 0;
        public override void SetLength(long v) { }
    }
}
