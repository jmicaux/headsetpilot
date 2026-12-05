using System.Net;
using System.Net.Sockets;
using HeadsetPilot.Bmap;
using HeadsetPilot.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;

namespace HeadsetPilot.Bluetooth;

public sealed record PairedDeviceInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Gère la liaison RFCOMM vers un casque appairé dans Windows :
/// recherche du bon service, connexion, détection des coupures et reconnexion automatique.
/// </summary>
public sealed class HeadsetConnection : IDisposable
{
    // UUID du service BMAP publié par les casques Bose (enregistrement SDP).
    public static readonly Guid BmapServiceUuid = Guid.Parse("00000000-deca-fade-deca-deafdecacaff");
    public static readonly Guid SerialPortUuid = Guid.Parse("00001101-0000-1000-8000-00805f9b34fb");

    private readonly AppSettings _settings;
    private BluetoothDevice? _device;
    private IDisposable? _socket;
    private BmapClient? _client;
    private CancellationTokenSource? _reconnectCts;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private DateTime _disconnectedSince = DateTime.MinValue;

    public BoseHeadset? Headset { get; private set; }
    public string? DeviceName => _device?.Name;
    public ulong LocalAdapterAddress { get; private set; }
    public bool IsLinked => _client?.IsOpen == true;
    public bool ReconnectPaused { get; set; }

    /// <summary>
    /// Vrai quand l'utilisateur a volontairement envoyé l'audio vers un autre appareil (un autre ordinateur par exemple) :
    /// la reconnexion automatique ne doit alors pas reprendre le casque de force.
    /// Remis à faux par « Récupérer le son ».
    /// </summary>
    public bool SentAway { get; private set; }

    /// <summary>
    /// Vrai après « Déconnecter ce PC » : aucune reconnexion automatique
    /// tant que l'utilisateur n'a pas cliqué sur « Connecter » ou « Récupérer le son ».
    /// </summary>
    public bool UserDisconnected { get; private set; }

    /// <summary>Vrai pendant une tentative de liaison.</summary>
    public bool IsConnecting { get; private set; }

    /// <summary>Vrai tant que la boucle de reconnexion automatique tourne.</summary>
    public bool IsCalling => _reconnectCts != null;

    /// <summary>Dernier problème à montrer à l'utilisateur, effacé à la liaison suivante.</summary>
    public string? LastProblem { get; private set; }

    public string DescribeUnlinked() => ReconnectPolicy.Describe(UserDisconnected, ReconnectPaused, SentAway, IsCalling);

    private bool MayCallDevice => ReconnectPolicy.MayCallDevice(_settings.AutoReconnect, ReconnectPaused, UserDisconnected, SentAway);

    public event Action<string>? Log;
    public event Action? StateChanged;

    public HeadsetConnection(AppSettings settings) => _settings = settings;

    private void L(string msg) => Log?.Invoke($"{DateTime.Now:HH:mm:ss} {msg}");

    /// <summary>Appareils Bluetooth classiques appairés dans Windows.</summary>
    public static async Task<List<PairedDeviceInfo>> ListPairedDevicesAsync()
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var infos = await DeviceInformation.FindAllAsync(selector);
        var usable = new List<PairedDeviceInfo>();
        foreach (var i in infos)
        {
            try
            {
                using var device = await BluetoothDevice.FromIdAsync(i.Id);
                if (device != null) usable.Add(new PairedDeviceInfo(i.Id, i.Name));
            }
            catch (Exception ex) when (ex is ArgumentException) { }
        }
        return usable
            .OrderByDescending(d => LooksLikeBose(d.Name))
            .ThenBy(d => d.Name)
            .ToList();
    }

    public static bool LooksLikeBose(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("bose") || n.Contains("qc") || n.Contains("quietcomfort") || n.Contains("nc 700")
            || n.Contains("soundsport") || n.Contains("earbuds");
    }

    /// <summary>Choisit le casque à piloter et lance la connexion.</summary>
    public async Task SelectDeviceAsync(string deviceId)
    {
        bool restoreAudio = UserDisconnected && deviceId == _settings.DeviceId;
        UserDisconnected = false;
        LastProblem = null;
        if (deviceId != _settings.DeviceId) SentAway = false;
        await DisconnectAsync();
        if (_device != null) _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        _device?.Dispose();

        _device = await BluetoothDevice.FromIdAsync(deviceId);
        if (_device == null) { L(Loc.T("Appareil introuvable.", "Device not found.")); return; }
        _device.ConnectionStatusChanged += OnConnectionStatusChanged;
        _settings.DeviceId = deviceId;
        _settings.Save();

        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter != null) LocalAdapterAddress = adapter.BluetoothAddress;
        }
        catch { }

        L(Loc.T($"Casque choisi : {_device.Name}", $"Selected device: {_device.Name}"));
        if (!await ConnectAsync(userInitiated: true))
        {
            // Appareil absent au lancement ou à la sélection : on commence à l'appeler.
            _disconnectedSince = DateTime.Now;
            StartReconnectLoop();
            StateChanged?.Invoke();
        }
        else if (restoreAudio) await PullAudioHereAsync();
    }

    private void OnConnectionStatusChanged(BluetoothDevice sender, object args)
    {
        L(sender.ConnectionStatus == BluetoothConnectionStatus.Connected
            ? Loc.T("Windows signale le casque connecté.", "Windows reports the device connected.")
            : Loc.T("Windows signale le casque déconnecté.", "Windows reports the device disconnected."));
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Connected && !IsLinked && !UserDisconnected)
        {
            _ = RetryControlAsync(sender);
        }
        else if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
        {
            _disconnectedSince = DateTime.Now;
            StartReconnectLoop();
        }
        StateChanged?.Invoke();
    }

    private bool _retrying;

    private async Task RetryControlAsync(BluetoothDevice device)
    {
        if (_retrying) return;
        _retrying = true;
        try
        {
            foreach (var delay in ControlRetry.DelaysSeconds)
            {
                await Task.Delay(TimeSpan.FromSeconds(delay));
                // Un autre appareil a pu être choisi pendant l'attente.
                if (!ReferenceEquals(device, _device)) return;
                if (!ControlRetry.ShouldContinue(IsLinked, UserDisconnected, device.ConnectionStatus == BluetoothConnectionStatus.Connected)) return;
                if (await ConnectAsync(userInitiated: false)) return;
            }
        }
        catch (ObjectDisposedException) { }
        finally { _retrying = false; }
    }

    /// <summary>
    /// Ouvre la liaison de contrôle. La requête SDP "non cachée" force Windows à
    /// contacter (pager) le casque : c'est aussi ce qui accélère la reconnexion
    /// quand on revient à portée.
    /// </summary>
    public async Task<bool> ConnectAsync(bool userInitiated)
    {
        if (_device == null) return false;
        if (!await _connectLock.WaitAsync(userInitiated ? 30_000 : 0)) return IsLinked;
        try
        {
            if (IsLinked) return true;
            IsConnecting = true;
            StateChanged?.Invoke();
            var services = await GetCandidateServicesAsync();
            if (services.Count == 0)
            {
                if (userInitiated) Problem(Loc.T("L'appareil ne répond pas. Vérifie qu'il est allumé, à portée, et qu'aucun autre programme ne le pilote sur ce PC.", "The device is not responding. Check that it is on, in range, and that no other program is controlling it on this PC."));
                return false;
            }

            // La recherche des services ci-dessus reste faite d'abord : c'est elle qui appelle le casque.
            bool directFirst = DirectChannelMemory.TryFirst(_settings.DirectChannelDeviceId, _settings.DeviceId);
            if (directFirst && await TryDirectLinkAsync(userInitiated)) return true;

            foreach (var svc in services)
            {
                var ok = await TryOpenAsync(svc);
                if (ok)
                {
                    _settings.ServiceKey = ServiceKey(svc);
                    _settings.DirectChannelDeviceId = null;
                    _settings.Save();
                    _disconnectedSince = DateTime.MinValue;
                    StopReconnectLoop();
                    await AfterConnectedAsync(userInitiated);
                    return true;
                }
            }
            if (!directFirst && await TryDirectLinkAsync(userInitiated)) return true;
            if (userInitiated) Problem(Loc.T("L'appareil répond mais refuse le pilotage. Ferme tout autre programme qui pilote le casque, puis lance le diagnostic (onglet Journal).", "The device answers but refuses control. Close any other program controlling the headphones, then run diagnostics (Log tab)."));
            return false;
        }
        catch (Exception ex)
        {
            Problem(Loc.T($"Connexion impossible : {ex.Message}", $"Connection failed: {ex.Message}"));
            return false;
        }
        finally
        {
            IsConnecting = false;
            _connectLock.Release();
            StateChanged?.Invoke();
        }
    }

    private async Task<bool> TryDirectLinkAsync(bool userInitiated)
    {
        if (!await TryOpenDirectChannelAsync()) return false;
        _settings.DirectChannelDeviceId = _settings.DeviceId;
        _settings.Save();
        _disconnectedSince = DateTime.MinValue;
        StopReconnectLoop();
        await AfterConnectedAsync(userInitiated);
        return true;
    }

    private static string ServiceKey(RfcommDeviceService s) => $"{s.ServiceId.Uuid}|{s.ConnectionServiceName}";

    /// <summary>
    /// Services RFCOMM du casque, dans l'ordre d'essai : celui qui a marché la dernière fois,
    /// puis le port série (SPP, canal 8 sur le QC35), puis les autres, et le service BMAP en dernier
    /// (sur certains modèles il ne fait qu'émettre une balise).
    /// </summary>
    private async Task<List<RfcommDeviceService>> GetCandidateServicesAsync()
    {
        var result = await _device!.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
        if (result.Error != BluetoothError.Success)
        {
            L(Loc.T($"Recherche des services : {result.Error}", $"Service lookup: {result.Error}"));
            return new List<RfcommDeviceService>();
        }
        var all = result.Services.ToList();
        int Rank(RfcommDeviceService s)
        {
            if (_settings.ServiceKey != null && ServiceKey(s) == _settings.ServiceKey) return 0;
            if (s.ServiceId.Uuid == SerialPortUuid) return 1;
            if (s.ServiceId.Uuid == BmapServiceUuid) return 3;
            return 2;
        }
        return all.OrderBy(Rank).ToList();
    }

    private async Task<bool> TryOpenAsync(RfcommDeviceService svc)
    {
        var label = $"Service {svc.ServiceId.Uuid} ({svc.ConnectionServiceName})";
        StreamSocket? socket = null;
        try
        {
            socket = new StreamSocket();
            var connect = socket.ConnectAsync(svc.ConnectionHostName, svc.ConnectionServiceName,
                svc.ProtectionLevel).AsTask();
            if (await Task.WhenAny(connect, Task.Delay(8000)) != connect) throw new TimeoutException(Loc.T("délai dépassé", "timed out"));
            await connect;

            var stream = new DuplexStream(socket.InputStream.AsStreamForRead(0), socket.OutputStream.AsStreamForWrite(0));
            await StartBmapAsync(stream, socket, label);
            return true;
        }
        catch (Exception ex)
        {
            L($"{label} : {ex.Message}");
            socket?.Dispose();
            return false;
        }
    }

    // Canal RFCOMM utilisé par le QC35 pour BMAP, d'après les projets open source.
    private const int DirectChannel = 8;

    /// <summary>
    /// Dernier recours quand le casque n'annonce pas son port série : ouverture du canal RFCOMM
    /// par son numéro, avec un socket Windows classique, sans passer par la recherche de services.
    /// </summary>
    private async Task<bool> TryOpenDirectChannelAsync()
    {
        var label = Loc.T($"Canal RFCOMM {DirectChannel} (accès direct)", $"RFCOMM channel {DirectChannel} (direct access)");
        Socket? socket = null;
        try
        {
            socket = new Socket(BluetoothEndPoint.Bluetooth, SocketType.Stream, (ProtocolType)3);
            var s = socket;
            var endPoint = new BluetoothEndPoint(_device!.BluetoothAddress, DirectChannel);
            // Exige une liaison authentifiée et chiffrée (SOL_RFCOMM, SO_BTH_AUTHENTICATE, SO_BTH_ENCRYPT).
            s.SetSocketOption((SocketOptionLevel)3, (SocketOptionName)unchecked((int)0x80000001), 1);
            s.SetSocketOption((SocketOptionLevel)3, (SocketOptionName)2, 1);
            var connect = Task.Run(() => s.Connect(endPoint));
            if (await Task.WhenAny(connect, Task.Delay(8000)) != connect) throw new TimeoutException(Loc.T("délai dépassé", "timed out"));
            await connect;

            await StartBmapAsync(new NetworkStream(socket, ownsSocket: true), socket, label);
            return true;
        }
        catch (Exception ex)
        {
            L($"{label} : {ex.Message}");
            socket?.Dispose();
            return false;
        }
    }

    /// <summary>Vérifie que le flux parle BMAP puis le retient comme liaison active.</summary>
    private async Task StartBmapAsync(Stream stream, IDisposable transport, string label)
    {
        var client = new BmapClient(stream);
        try
        {
            client.Log += m => { if (_settings.VerboseLog) L(m); };

            var headset = new BoseHeadset(client);
            await headset.InitAsync();
            // Test : lecture du firmware. Une réponse BMAP valide, même une erreur, prouve le bon canal.
            var probe = await client.RequestAsync(0, 5, BmapOp.Get, null, 2000, throwOnError: false);
            L(Loc.T($"{label} : répond en BMAP.", $"{label}: answers in BMAP."));

            _socket = transport;
            _client = client;
            client.Closed += OnLinkClosed;
            Headset = headset;
            headset.Apply(probe);
            headset.AttachNotifications();
            // Boutons de l'appareil, batterie : l'interface doit suivre.
            headset.Changed += () => StateChanged?.Invoke();
            LastProblem = null;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task AfterConnectedAsync(bool userInitiated)
    {
        L(Loc.T("Liaison de contrôle établie.", "Control link established."));
        if (Headset == null) return;
        await Headset.RefreshAsync();

        // Après une reconnexion automatique, on demande au casque de rebrancher l'audio sur ce PC.
        if (!userInitiated && ReconnectPolicy.MayPullAudio(_settings.ForceAudioOnReconnect, _settings.AutoReconnect, ReconnectPaused, UserDisconnected, SentAway)) await PullAudioHereAsync(quiet: true, userInitiated: false);
        StateChanged?.Invoke();
    }

    private void OnLinkClosed()
    {
        L(Loc.T("Liaison de contrôle perdue.", "Control link lost."));
        Headset = null;
        _client = null;
        try { _socket?.Dispose(); } catch { }
        _socket = null;
        if (_disconnectedSince == DateTime.MinValue) _disconnectedSince = DateTime.Now;
        StartReconnectLoop();
        StateChanged?.Invoke();
    }

    /// <summary>
    /// "Récupérer le casque" : force la liaison puis demande au casque de connecter l'audio à ce PC.
    /// </summary>
    public async Task PullAudioHereAsync(bool quiet = false, bool userInitiated = true)
    {
        if (userInitiated) { SentAway = false; UserDisconnected = false; LastProblem = null; }
        if (!IsLinked)
        {
            if (!userInitiated) return;
            if (!await ConnectAsync(userInitiated: true))
            {
                StartReconnectLoop();
                StateChanged?.Invoke();
                return;
            }
        }
        var h = Headset;
        if (h == null) return;
        await h.RefreshSourcesAsync();
        var me = h.FindSource(LocalAdapterAddress);
        if (me == null)
        {
            if (!quiet) Problem(Loc.T("Ce PC n'apparaît pas dans la liste des appareils mémorisés.", "This PC is not in the list of remembered devices."));
            return;
        }
        // On envoie la demande même si le casque nous voit déjà "connecté" : la liaison de contrôle
        // peut être active sans que le profil audio le soit. Une demande superflue est sans effet.
        try
        {
            await h.ConnectSourceAsync(me.Mac);
            L(Loc.T("Audio demandé sur ce PC.", "Audio requested on this PC."));
        }
        catch (Exception ex) { if (!quiet) Problem(Loc.T($"L'appareil a refusé : {ex.Message}", $"The device refused: {ex.Message}")); }
    }

    /// <summary>Envoie l'audio vers une autre source mémorisée et suspend la reprise automatique.</summary>
    public async Task SendAudioToAsync(PairedSource target)
    {
        var h = Headset ?? throw new InvalidOperationException(Loc.T("Casque non relié.", "Device not connected."));
        var me = h.FindSource(LocalAdapterAddress);
        bool toThisPc = me != null && me.Mac.SequenceEqual(target.Mac);
        if (toThisPc) { await PullAudioHereAsync(); return; }
        // Relu avant de décider : l'état mémorisé peut dater.
        await h.RefreshSourcesAsync();
        bool alreadyConnected = h.Sources.FirstOrDefault(s => s.Mac.SequenceEqual(target.Mac))?.IsConnected == true;
        try { await AudioHandover.SendAsync(SentAway, alreadyConnected, v => SentAway = v, () => h.ConnectSourceAsync(target.Mac)); }
        catch (BmapException ex) when (ex.Response == null)
        {
            throw new BmapException(Loc.T($"La bascule vers {target.Name} n'a pas été confirmée. L'appareil a pu lâcher ce PC.", $"The switch to {target.Name} was not confirmed. The device may have dropped this PC."));
        }
        L(alreadyConnected
            ? Loc.T($"Audio demandé sur {target.Name}, déjà connecté. Reconnexion auto inchangée.", $"Audio requested on {target.Name}, already connected. Auto-reconnect unchanged.")
            : Loc.T($"Audio envoyé vers {target.Name}. Reconnexion auto en veille jusqu'à « Récupérer le son ».", $"Audio sent to {target.Name}. Auto-reconnect paused until 'Bring audio to this PC'."));
    }

    // --- Reconnexion automatique ------------------------------------------------

    private void StartReconnectLoop()
    {
        if (_device == null || !MayCallDevice) return;
        if (_reconnectCts != null) return;
        if (_disconnectedSince == DateTime.MinValue) _disconnectedSince = DateTime.Now;
        var cts = new CancellationTokenSource();
        _reconnectCts = cts;
        _ = Task.Run(async () =>
        {
            L(Loc.T($"Reconnexion automatique : un essai toutes les {_settings.ReconnectIntervalSeconds} s pendant {_settings.ReconnectWindowMinutes} min.", $"Auto-reconnect: one attempt every {_settings.ReconnectIntervalSeconds} s for {_settings.ReconnectWindowMinutes} min."));
            while (!cts.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(3, _settings.ReconnectIntervalSeconds)), cts.Token); }
                catch (OperationCanceledException) { break; }
                if (IsLinked) break;
                if (!MayCallDevice) break;
                if (_disconnectedSince != DateTime.MinValue &&
                    DateTime.Now - _disconnectedSince > TimeSpan.FromMinutes(_settings.ReconnectWindowMinutes))
                {
                    L(Loc.T("Fenêtre de reconnexion écoulée, j'arrête d'appeler le casque. Utilise « Récupérer le son » au besoin.", "Reconnection window over, no more attempts. Use 'Bring audio to this PC' if needed."));
                    break;
                }
                if (await ConnectAsync(userInitiated: false)) break;
            }
            if (ReferenceEquals(_reconnectCts, cts))
            {
                _reconnectCts = null;
                _disconnectedSince = DateTime.MinValue;
                StateChanged?.Invoke();
            }
        });
    }

    /// <summary>À appeler quand les options ou la mise en pause changent.</summary>
    public void ApplyReconnectSettings()
    {
        if (!MayCallDevice) StopReconnectLoop();
        else if (!IsLinked)
        {
            _disconnectedSince = DateTime.Now; // la fenêtre repart à la reprise
            StartReconnectLoop();
        }
        StateChanged?.Invoke();
    }

    private void Problem(string message)
    {
        LastProblem = message;
        L(message);
        StateChanged?.Invoke();
    }

    private void StopReconnectLoop()
    {
        _reconnectCts?.Cancel();
        _reconnectCts = null;
    }

    /// <summary>
    /// Demande au casque de couper sa connexion avec ce PC (son compris), puis ferme la liaison de contrôle.
    /// </summary>
    public async Task DisconnectThisPcAsync()
    {
        // Posé avant tout : la coupure elle-même ne doit pas relancer la reconnexion.
        UserDisconnected = true;
        StopReconnectLoop();
        var h = Headset;
        if (h != null)
        {
            try
            {
                await h.RefreshSourcesAsync();
                var me = h.FindSource(LocalAdapterAddress);
                if (me == null) Problem(Loc.T("Ce PC n'apparaît pas dans la liste de l'appareil : le son reste connecté.", "This PC is not in the device list: audio stays connected."));
                else
                {
                    await h.DisconnectSourceAsync(me.Mac);
                    L(Loc.T("Déconnexion de ce PC demandée.", "Disconnection of this PC requested."));
                }
            }
            catch (Exception ex) { Problem(Loc.T($"Coupure du son non confirmée : {ex.Message}", $"Audio disconnection not confirmed: {ex.Message}")); }
        }
        await DisconnectAsync();
    }

    public async Task DisconnectAsync()
    {
        StopReconnectLoop();
        var c = _client;
        _client = null;
        Headset = null;
        if (c != null)
        {
            c.Closed -= OnLinkClosed;
            await Task.Run(c.Dispose);
        }
        try { _socket?.Dispose(); } catch { }
        _socket = null;
        StateChanged?.Invoke();
    }

    /// <summary>Diagnostic complet : services RFCOMM puis lectures BMAP brutes.</summary>
    public async Task<string> RunDiagnosticAsync()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"HeadsetPilot {typeof(HeadsetConnection).Assembly.GetName().Version}");
        sb.AppendLine($"Windows {Environment.OSVersion.Version}");
        if (_device == null) { sb.AppendLine(Loc.T("Aucun casque choisi.", "No device selected.")); return sb.ToString(); }
        sb.AppendLine(Loc.T($"Appareil : {_device.Name}", $"Device: {_device.Name}"));
        sb.AppendLine(Loc.T($"État Windows : {_device.ConnectionStatus}", $"Windows state: {_device.ConnectionStatus}"));
        var result = await _device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
        sb.AppendLine($"Services RFCOMM ({result.Error}) :");
        foreach (var s in result.Services)
            sb.AppendLine(Loc.T($"  {s.ServiceId.Uuid}  nom de connexion={s.ConnectionServiceName}", $"  {s.ServiceId.Uuid}  connection name={s.ConnectionServiceName}"));
        sb.AppendLine($"{Loc.T("Service retenu", "Selected service")} : {_settings.ServiceKey ?? Loc.T("(aucun)", "(none)")}");
        if (Headset != null)
        {
            sb.AppendLine(Loc.T("Lectures BMAP :", "BMAP readings:"));
            sb.Append(await Headset.DumpAsync());
        }
        else sb.AppendLine(Loc.T("Pas de liaison BMAP active.", "No active BMAP link."));
        return sb.ToString();
    }

    public void Dispose()
    {
        StopReconnectLoop();
        // Détachés avant de fermer : la fermeture ne doit pas relancer la reconnexion.
        if (_client != null) _client.Closed -= OnLinkClosed;
        if (_device != null) _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        _client?.Dispose();
        _socket?.Dispose();
        _device?.Dispose();
    }
}

/// <summary>Adresse d'un canal RFCOMM pour un socket Windows (structure SOCKADDR_BTH, 30 octets).</summary>
internal sealed class BluetoothEndPoint : EndPoint
{
    public const AddressFamily Bluetooth = (AddressFamily)32;
    private readonly ulong _address;
    private readonly int _channel;
    public BluetoothEndPoint(ulong address, int channel) { _address = address; _channel = channel; }
    public override AddressFamily AddressFamily => Bluetooth;
    public override SocketAddress Serialize()
    {
        var a = new SocketAddress(Bluetooth, 30);
        for (int i = 0; i < 8; i++) a[2 + i] = (byte)(_address >> (8 * i));
        for (int i = 0; i < 4; i++) a[26 + i] = (byte)(_channel >> (8 * i));
        return a;
    }
}

/// <summary>Assemble le flux d'entrée et le flux de sortie du socket en un seul <see cref="Stream"/>.</summary>
internal sealed class DuplexStream : Stream
{
    private readonly Stream _in, _out;
    public DuplexStream(Stream input, Stream output) { _in = input; _out = output; }
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => _in.Read(buffer, offset, count);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => _in.ReadAsync(buffer, ct);
    public override void Write(byte[] buffer, int offset, int count) => _out.Write(buffer, offset, count);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => _out.WriteAsync(buffer, ct);
    public override void Flush() => _out.Flush();
    public override Task FlushAsync(CancellationToken ct) => _out.FlushAsync(ct);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing) { try { _in.Dispose(); } catch { } try { _out.Dispose(); } catch { } }
        base.Dispose(disposing);
    }
}
