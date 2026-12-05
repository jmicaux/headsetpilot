using HeadsetPilot.Core;
namespace HeadsetPilot.Bmap;

/// <summary>
/// Client BMAP indépendant du transport : il lit et écrit sur un <see cref="Stream"/>
/// (socket RFCOMM sous Windows, flux mémoire dans les tests).
/// Les requêtes sont sérialisées ; les messages non sollicités (STATUS envoyés
/// par le casque quand on appuie sur un bouton, niveau de batterie...) sont
/// remontés par l'événement <see cref="Notification"/>.
/// </summary>
public sealed class BmapClient : IDisposable
{
    private readonly Stream _stream;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly object _pendingLock = new();
    private PendingRequest? _pending;
    private readonly Task _readerTask;

    public event Action<BmapPacket>? Notification;
    public event Action<string>? Log;
    public event Action? Closed;

    public bool IsOpen => !_cts.IsCancellationRequested;

    private sealed class PendingRequest
    {
        public required byte FBlock { get; init; }
        public required byte Function { get; init; }
        public TaskCompletionSource<BmapPacket> Tcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public BmapPacket? Processing { get; set; }
        public bool AcceptProcessing { get; init; }
    }

    public BmapClient(Stream stream)
    {
        _stream = stream;
        _readerTask = Task.Run(ReadLoopAsync);
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[4096];
        int filled = 0;
        var packets = new List<BmapPacket>();
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                if (filled == buffer.Length) filled = 0; // flux illisible : on repart de zéro
                int read = await _stream.ReadAsync(buffer.AsMemory(filled), _cts.Token).ConfigureAwait(false);
                if (read <= 0) break;
                filled += read;

                packets.Clear();
                int consumed = BmapPacket.ParseStream(buffer.AsSpan(0, filled), packets);
                if (consumed > 0)
                {
                    Buffer.BlockCopy(buffer, consumed, buffer, 0, filled - consumed);
                    filled -= consumed;
                }
                foreach (var p in packets) Dispatch(p);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log?.Invoke(Loc.T($"Lecture interrompue : {ex.Message}", $"Read interrupted: {ex.Message}"));
        }
        finally
        {
            _cts.Cancel();
            lock (_pendingLock)
            {
                _pending?.Tcs.TrySetException(new BmapException(Loc.T("Connexion fermée.", "Connection closed.")));
                _pending = null;
            }
            Closed?.Invoke();
        }
    }

    private void Dispatch(BmapPacket packet)
    {
        Log?.Invoke("<- " + packet);
        lock (_pendingLock)
        {
            var p = _pending;
            if (p != null && p.FBlock == packet.FBlock && p.Function == packet.Function)
            {
                if (packet.Op == BmapOp.Processing)
                {
                    // Les commandes de connexion/déconnexion de source ([4.1], [4.2]) ne renvoient
                    // qu'un PROCESSING : on le prend comme accusé de réception.
                    if (p.AcceptProcessing) { p.Tcs.TrySetResult(packet); _pending = null; }
                    else p.Processing = packet; // on attend le RESULT qui suit, sinon on s'en contentera
                }
                else if (packet.Op is BmapOp.Status or BmapOp.Result or BmapOp.Error)
                {
                    p.Tcs.TrySetResult(packet);
                    _pending = null;
                }
            }
        }
        // Tout STATUS est aussi diffusé : l'interface se met à jour même pour nos propres réponses.
        if (packet.Op == BmapOp.Status || packet.Op == BmapOp.Result) Notification?.Invoke(packet);
    }

    /// <summary>Envoie un paquet sans attendre de réponse.</summary>
    public async Task SendAsync(BmapPacket packet)
    {
        var bytes = packet.ToBytes();
        Log?.Invoke("-> " + packet);
        await _stream.WriteAsync(bytes, _cts.Token).ConfigureAwait(false);
        await _stream.FlushAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// Envoie une requête et attend la réponse portant les mêmes bloc/fonction.
    /// Une réponse ERROR lève une <see cref="BmapException"/> si <paramref name="throwOnError"/> est vrai.
    /// </summary>
    public async Task<BmapPacket> RequestAsync(byte fblock, byte func, BmapOp op, byte[]? payload = null,
        int timeoutMs = 2000, bool throwOnError = true, bool acceptProcessing = false)
    {
        if (!IsOpen) throw new BmapException(Loc.T("Connexion fermée.", "Connection closed."));
        await _requestLock.WaitAsync(_cts.Token).ConfigureAwait(false);
        PendingRequest pending;
        try
        {
            pending = new PendingRequest { FBlock = fblock, Function = func, AcceptProcessing = acceptProcessing };
            lock (_pendingLock) _pending = pending;

            await SendAsync(new BmapPacket(fblock, func, op, payload ?? Array.Empty<byte>())).ConfigureAwait(false);

            var done = await Task.WhenAny(pending.Tcs.Task, Task.Delay(timeoutMs, _cts.Token)).ConfigureAwait(false);
            BmapPacket response;
            if (done == pending.Tcs.Task)
            {
                response = await pending.Tcs.Task.ConfigureAwait(false);
            }
            else if (pending.Processing != null)
            {
                response = pending.Processing; // certains firmwares appliquent en asynchrone
            }
            else
            {
                throw new BmapException(Loc.T($"Pas de réponse à [{fblock}.{func}] {op}.", $"No answer to [{fblock}.{func}] {op}."));
            }

            if (throwOnError && response.Op == BmapOp.Error)
                throw new BmapException(Loc.T($"Le casque a refusé [{fblock}.{func}] : {response.ErrorName}", $"The device refused [{fblock}.{func}]: {response.ErrorName}"), response);
            return response;
        }
        finally
        {
            lock (_pendingLock)
            {
                if (_pending != null && _pending.FBlock == fblock && _pending.Function == func) _pending = null;
            }
            _requestLock.Release();
        }
    }

    public Task<BmapPacket> GetAsync(byte fblock, byte func, byte[]? payload = null, int timeoutMs = 2000)
        => RequestAsync(fblock, func, BmapOp.Get, payload, timeoutMs);

    public Task<BmapPacket> SetGetAsync(byte fblock, byte func, byte[] payload, int timeoutMs = 2000)
        => RequestAsync(fblock, func, BmapOp.SetGet, payload, timeoutMs);

    public Task<BmapPacket> StartAsync(byte fblock, byte func, byte[]? payload = null, int timeoutMs = 3000)
        => RequestAsync(fblock, func, BmapOp.Start, payload, timeoutMs, acceptProcessing: true);

    public void Dispose()
    {
        _cts.Cancel();
        try { _stream.Dispose(); } catch { }
        try { _readerTask.Wait(500); } catch { }
    }
}
