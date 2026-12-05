namespace HeadsetPilot.Bmap;

/// <summary>Opérateurs BMAP (Bose Messaging and Protocol).</summary>
public enum BmapOp : byte
{
    Set = 0,
    Get = 1,
    SetGet = 2,
    Status = 3,
    Error = 4,
    Start = 5,
    Result = 6,
    Processing = 7,
}

/// <summary>Un paquet BMAP : [fblock, function, flags, longueur, ...payload].</summary>
public sealed record BmapPacket(byte FBlock, byte Function, BmapOp Op, byte[] Payload)
{
    public static readonly string[] ErrorNames =
    {
        "Unknown", "Length", "Checksum", "FblockNotSupported", "FunctionNotSupported",
        "OperatorNotSupported", "InvalidData", "DataUnavailable", "Runtime", "Timeout",
        "InvalidState", "11", "12", "13", "14", "InvalidTransition",
    };

    public byte[] ToBytes()
    {
        if (Payload.Length > 255) throw new ArgumentException("Payload BMAP trop long (max 255 octets).");
        var buf = new byte[4 + Payload.Length];
        buf[0] = FBlock;
        buf[1] = Function;
        buf[2] = (byte)((byte)Op & 0x0F);
        buf[3] = (byte)Payload.Length;
        Payload.CopyTo(buf, 4);
        return buf;
    }

    public string ErrorName => Op == BmapOp.Error && Payload.Length > 0
        ? (Payload[0] < ErrorNames.Length ? ErrorNames[Payload[0]] : Payload[0] == 20 ? "InsecureTransport" : $"err{Payload[0]}")
        : "";

    public override string ToString()
    {
        var hex = Convert.ToHexString(Payload).ToLowerInvariant();
        return Op == BmapOp.Error
            ? $"[{FBlock}.{Function}] ERROR {ErrorName} ({hex})"
            : $"[{FBlock}.{Function}] {Op.ToString().ToUpperInvariant()} {hex}";
    }

    /// <summary>
    /// Plus grand numéro de bloc fonctionnel accepté lors de l'analyse.
    /// Sert à se resynchroniser quand le flux contient autre chose que du BMAP
    /// (certains canaux émettent une balise "ff 55 02 00 ee 10").
    /// </summary>
    private const byte MaxFBlock = 31;

    /// <summary>
    /// Extrait autant de paquets complets que possible depuis <paramref name="buffer"/>.
    /// Retourne le nombre d'octets consommés ; le reste doit être conservé pour la lecture suivante.
    /// </summary>
    public static int ParseStream(ReadOnlySpan<byte> buffer, List<BmapPacket> output, bool responsesOnly = true)
    {
        int pos = 0;
        while (buffer.Length - pos >= 4)
        {
            byte fblock = buffer[pos];
            byte flags = buffer[pos + 2];
            byte op = (byte)(flags & 0x0F);
            // Le casque n'émet que des réponses : STATUS, ERROR, RESULT ou PROCESSING,
            // avec les bits de poids fort à zéro (constaté sur QC35 et NC700 par SaorCon et based-connect).
            bool valid = responsesOnly
                ? (op is 3 or 4 or 6 or 7) && (flags & 0xF0) == 0
                : op <= 7;
            if (fblock > MaxFBlock || !valid)
            {
                pos++; // octet parasite : on avance d'un cran pour se resynchroniser
                continue;
            }
            int len = buffer[pos + 3];
            if (buffer.Length - pos < 4 + len) break; // paquet incomplet
            var payload = buffer.Slice(pos + 4, len).ToArray();
            output.Add(new BmapPacket(fblock, buffer[pos + 1], (BmapOp)op, payload));
            pos += 4 + len;
        }
        return pos;
    }
}

public sealed class BmapException : Exception
{
    public BmapPacket? Response { get; }
    public BmapException(string message, BmapPacket? response = null) : base(message) => Response = response;
}
