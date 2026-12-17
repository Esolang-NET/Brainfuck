// The state token API is available on net10.0 and later only: it uses
// Brotli, UInt128, and SHA256.HashData, which netstandard2.0/2.1 do
// not provide. The MCP server and CLI (net11.0) share this code so a
// state token issued by one can be resumed by the other.
#if NET10_0_OR_GREATER
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Esolang.Brainfuck.Processor;

// State token format, shared by replication across the Esolang-NET MCP
// servers (Brainfuck / Piet / Funge). The common envelope is identical in
// every repository; only the language payload differs. Keep this file in
// sync with its counterparts when the format changes.
//
// Envelope (before base58 encoding):
//   [magic 'E' 'S'][version = 1][language tag][flags]
//   [payload, possibly compressed][CRC32, 4 bytes little-endian]
// Language tags: Brainfuck = 1, Piet = 2, Funge = 3.
// Flags: bits 0-1 compression (0 = none, 1 = raw Deflate, 2 = Brotli),
// bit 2 = source embedded in the payload. All other bits are rejected.
// The CRC32 (IEEE) covers the header plus the compressed payload; it
// detects corruption and copy/paste truncation, not tampering. Tokens
// are therefore validated structurally and semantically on decode, and
// a decoded state is only ever executed inside the usual server limits.
//
// Payload primitives: unsigned integers are LEB128 varints, signed
// integers are zigzag-encoded LEB128 varints, strings are a varint byte
// length plus UTF-8 bytes, and byte arrays are a varint length plus the
// raw bytes.
//
// Brainfuck payload, in order:
//   source string (embedded) or 16-byte SHA-256 prefix of the source
//   UTF-8 bytes (hash only), custom-syntax flag (0 or 1), the eight
//   effective syntax strings in BrainfuckOptions order when the flag
//   is 1, sequences index, tape pointer index, cumulative steps,
//   cumulative input bytes consumed, last executed instruction
//   (-1 = none, otherwise the BrainfuckSequence value), full tape
//   length, input-closed flag (0 or 1), and the tape bytes with
//   trailing zero cells trimmed (the tape is re-extended with zeros
//   to the full length on decode, so the reported tape length matches
//   re-execution). The default syntax is represented by flag 0 and
//   stores no strings. A custom syntax is always stored in full,
//   including in hash-only tokens: the source hash covers only the
//   source, because resuming must re-parse the supplied source with
//   the syntax that produced the saved instruction index, and that
//   syntax cannot be recovered from a hash. The program is re-parsed
//   from the source plus the stored (or default) syntax on decode.

/// <summary>Why a state token could not be decoded.</summary>
public enum StateTokenError
{
    /// <summary>Decoding succeeded.</summary>
    None,
    /// <summary>The token is not a well-formed state token (bad base58, magic, flags, CRC, or payload structure).</summary>
    Malformed,
    /// <summary>The token format version is not supported by this reader.</summary>
    VersionMismatch,
    /// <summary>The token was issued for a different language.</summary>
    LanguageMismatch,
    /// <summary>The token or its expanded payload exceeds the size limits.</summary>
    LimitExceeded,
}

/// <summary>
/// The state token envelope shared across the Esolang-NET languages:
/// magic, version, language tag, compression/source flags, payload,
/// and CRC32, base58-encoded. See the file header for the format.
/// </summary>
public static class StateTokenFormat
{
    /// <summary>Current envelope format version.</summary>
    public const byte CurrentVersion = 1;
    /// <summary>Language tag for Brainfuck tokens.</summary>
    public const byte BrainfuckLanguageTag = 1;
    /// <summary>Maximum accepted state token length in characters.</summary>
    public const int MaxTokenLength = 1_000_000;
    /// <summary>Maximum expanded payload length in bytes.</summary>
    public const int MaxPayloadLength = 16 * 1024 * 1024;

    const byte Magic0 = (byte)'E';
    const byte Magic1 = (byte)'S';
    const int HeaderLength = 5;
    const int CrcLength = 4;
    const byte CompressionMask = 0b0000_0011;
    const byte SourceEmbeddedFlag = 0b0000_0100;
    const byte KnownFlagsMask = 0b0000_0111;

    /// <summary>
    /// Encodes a payload into a base58 state token, trying no
    /// compression, raw Deflate, and Brotli and keeping the smallest.
    /// </summary>
    /// <param name="languageTag">Language tag for the envelope header.</param>
    /// <param name="sourceEmbedded">Whether the payload embeds the source.</param>
    /// <param name="payload">Language payload bytes.</param>
    /// <returns>The base58 state token.</returns>
    public static string Encode(byte languageTag, bool sourceEmbedded, byte[] payload)
        => Base58.Encode(EncodeEnvelope(languageTag, sourceEmbedded, payload));

    /// <summary>
    /// Builds the binary envelope (header, compressed payload, CRC32)
    /// without the base58 step, so callers can reject oversized states
    /// before paying for the base conversion.
    /// </summary>
    /// <param name="languageTag">Language tag for the envelope header.</param>
    /// <param name="sourceEmbedded">Whether the payload embeds the source.</param>
    /// <param name="payload">Language payload bytes.</param>
    /// <returns>The binary envelope bytes.</returns>
    public static byte[] EncodeEnvelope(byte languageTag, bool sourceEmbedded, byte[] payload)
    {
        var best = payload;
        var bestCompression = 0;
        var deflated = Compress(payload, static stream => new DeflateStream(stream, CompressionLevel.Optimal, leaveOpen: true));
        if (deflated.Length < best.Length)
        {
            best = deflated;
            bestCompression = 1;
        }
        var brotlied = CompressBrotli(payload);
        if (brotlied.Length < best.Length)
        {
            best = brotlied;
            bestCompression = 2;
        }

        var flags = (byte)(bestCompression | (sourceEmbedded ? SourceEmbeddedFlag : 0));
        var bytes = new byte[HeaderLength + best.Length + CrcLength];
        bytes[0] = Magic0;
        bytes[1] = Magic1;
        bytes[2] = CurrentVersion;
        bytes[3] = languageTag;
        bytes[4] = flags;
        best.CopyTo(bytes, HeaderLength);
        var crc = Crc32(bytes.AsSpan(0, HeaderLength + best.Length));
        bytes[^4] = (byte)crc;
        bytes[^3] = (byte)(crc >> 8);
        bytes[^2] = (byte)(crc >> 16);
        bytes[^1] = (byte)(crc >> 24);
        return bytes;
    }

    /// <summary>
    /// Decodes and validates a state token envelope for the expected
    /// language, returning the decompressed payload.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="expectedLanguageTag">Language tag the token must carry.</param>
    /// <param name="payload">Decompressed payload, or empty when decoding fails.</param>
    /// <param name="sourceEmbedded">Whether the payload embeds the source.</param>
    /// <param name="error">Why decoding failed, or <see cref="StateTokenError.None"/> on success.</param>
    /// <returns><see langword="true"/> when the envelope decoded and validated.</returns>
    public static bool TryDecode(
        string token,
        byte expectedLanguageTag,
        out byte[] payload,
        out bool sourceEmbedded,
        out StateTokenError error)
    {
        payload = [];
        sourceEmbedded = false;
        error = StateTokenError.None;

        if (token.Length > MaxTokenLength)
        {
            error = StateTokenError.LimitExceeded;
            return false;
        }
        if (!Base58.TryDecode(token, out var bytes) || bytes.Length < HeaderLength + CrcLength)
        {
            error = StateTokenError.Malformed;
            return false;
        }
        if (bytes[0] != Magic0 || bytes[1] != Magic1)
        {
            error = StateTokenError.Malformed;
            return false;
        }
        // Verify the CRC before interpreting the header, so a corrupted
        // token reports as malformed rather than as a version or
        // language mismatch. Genuine other-version or other-language
        // tokens carry a valid CRC and still report distinctly below.
        var expectedCrc = (uint)(bytes[^4] | (bytes[^3] << 8) | (bytes[^2] << 16) | (bytes[^1] << 24));
        if (Crc32(bytes.AsSpan(0, bytes.Length - CrcLength)) != expectedCrc)
        {
            error = StateTokenError.Malformed;
            return false;
        }
        if (bytes[2] != CurrentVersion)
        {
            error = StateTokenError.VersionMismatch;
            return false;
        }
        if (bytes[3] != expectedLanguageTag)
        {
            error = StateTokenError.LanguageMismatch;
            return false;
        }
        var flags = bytes[4];
        var compression = flags & CompressionMask;
        if ((flags & ~KnownFlagsMask) != 0 || compression == 3)
        {
            error = StateTokenError.Malformed;
            return false;
        }

        sourceEmbedded = (flags & SourceEmbeddedFlag) != 0;
        var compressed = bytes.AsSpan(HeaderLength, bytes.Length - HeaderLength - CrcLength).ToArray();
        switch (compression)
        {
            case 0:
                // The token length cap already bounds this well below
                // MaxPayloadLength.
                payload = compressed;
                return true;
            case 1:
                return TryDecompress(compressed, static stream => new DeflateStream(stream, CompressionMode.Decompress), out payload, out error);
            default:
                return TryDecompress(compressed, static stream => new BrotliStream(stream, CompressionMode.Decompress), out payload, out error);
        }
    }

    static byte[] CompressBrotli(byte[] payload)
    {
        // BrotliStream with CompressionLevel.Optimal uses quality 11,
        // which takes seconds on large incompressible payloads; quality
        // 6 keeps most of the size win at a fraction of the cost. The
        // destination is sized with GetMaxCompressedLength, so
        // TryCompress cannot fail for this quality/window pair; if it
        // ever did, returning the payload itself keeps Brotli from
        // being selected (it is not smaller than the uncompressed form).
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(payload.Length)];
        return BrotliEncoder.TryCompress(payload, buffer, out var written, quality: 6, window: 22)
            ? buffer[..written]
            : payload;
    }

    static byte[] Compress(byte[] payload, Func<Stream, Stream> wrap)
    {
        using var output = new MemoryStream();
        using (var compressor = wrap(output))
            compressor.Write(payload);
        return output.ToArray();
    }

    static bool TryDecompress(
        byte[] compressed,
        Func<Stream, Stream> wrap,
        out byte[] payload,
        out StateTokenError error)
    {
        payload = [];
        error = StateTokenError.None;
        try
        {
            using var input = new MemoryStream(compressed);
            using var decompressor = wrap(input);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = decompressor.Read(buffer)) > 0)
            {
                if (output.Length + read > MaxPayloadLength)
                {
                    error = StateTokenError.LimitExceeded;
                    return false;
                }
                output.Write(buffer, 0, read);
            }
            payload = output.ToArray();
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            error = StateTokenError.Malformed;
            return false;
        }
    }

    static readonly uint[] CrcTable = BuildCrcTable();

    static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var i = 0u; i < table.Length; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            table[i] = crc;
        }
        return table;
    }

    /// <summary>Computes the IEEE CRC32 used by the envelope.</summary>
    /// <param name="bytes">Bytes to checksum.</param>
    /// <returns>The CRC32 value.</returns>
    public static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }
}

/// <summary>
/// Base58 (Bitcoin alphabet) encoding, implemented locally so the MCP
/// server stays Native AOT safe without an extra dependency. Leading
/// zero bytes map to leading '1' characters.
/// </summary>
public static class Base58
{
    const string Alphabet = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";

    // 58^10 fits in 59 bits, so ten digits convert per limb operation.
    const int ChunkDigits = 10;
    const ulong ChunkBase = 430_804_206_899_405_824UL; // 58^10

    static readonly sbyte[] ReverseAlphabet = BuildReverseAlphabet();

    static sbyte[] BuildReverseAlphabet()
    {
        var reverse = new sbyte[128];
        Array.Fill(reverse, (sbyte)-1);
        for (var i = 0; i < Alphabet.Length; i++)
            reverse[Alphabet[i]] = (sbyte)i;
        return reverse;
    }

    /// <summary>Encodes bytes as base58; leading zero bytes become leading '1' characters.</summary>
    /// <param name="bytes">Bytes to encode.</param>
    /// <returns>The base58 string.</returns>
    public static string Encode(byte[] bytes)
    {
        var leadingZeros = 0;
        while (leadingZeros < bytes.Length && bytes[leadingZeros] == 0)
            leadingZeros++;

        // Little-endian base-2^64 limbs packed directly from the
        // remaining big-endian bytes. The conversion as a whole is
        // quadratic in the token size, which is fine for typical
        // (sub-kilobyte) tokens; near-cap tokens take seconds.
        var limbs = new List<ulong>();
        for (var i = bytes.Length - 1; i >= leadingZeros; i -= 8)
        {
            ulong limb = 0;
            for (var j = Math.Max(leadingZeros, i - 7); j <= i; j++)
                limb = (limb << 8) | bytes[j];
            limbs.Add(limb);
        }

        var digits = new List<char>();
        while (limbs.Count > 0)
        {
            var chunk = Divide(limbs);
            if (limbs.Count == 0)
            {
                // Most significant chunk: no zero padding.
                while (chunk > 0)
                {
                    digits.Add(Alphabet[(int)(chunk % 58)]);
                    chunk /= 58;
                }
            }
            else
            {
                for (var i = 0; i < ChunkDigits; i++)
                {
                    digits.Add(Alphabet[(int)(chunk % 58)]);
                    chunk /= 58;
                }
            }
        }
        digits.Reverse();
        return new string('1', leadingZeros) + new string([.. digits]);
    }

    /// <summary>Decodes a base58 string.</summary>
    /// <param name="text">Base58 text to decode.</param>
    /// <param name="bytes">Decoded bytes, or empty when decoding fails.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is valid base58.</returns>
    public static bool TryDecode(string text, out byte[] bytes)
    {
        bytes = [];
        if (text.Length == 0)
            return false;

        var leadingOnes = 0;
        while (leadingOnes < text.Length && text[leadingOnes] == '1')
            leadingOnes++;

        var limbs = new List<ulong>();
        var index = leadingOnes;
        var firstChunkDigits = (text.Length - leadingOnes) % ChunkDigits;
        if (firstChunkDigits != 0)
        {
            if (!TryParseChunk(text, index, firstChunkDigits, out var chunk, out var chunkBase))
                return false;
            MultiplyAdd(limbs, chunkBase, chunk);
            index += firstChunkDigits;
        }
        while (index < text.Length)
        {
            if (!TryParseChunk(text, index, ChunkDigits, out var chunk, out _))
                return false;
            MultiplyAdd(limbs, ChunkBase, chunk);
            index += ChunkDigits;
        }

        var bodyLength = 0;
        if (limbs.Count > 0)
        {
            bodyLength = (limbs.Count - 1) * 8 + 1;
            for (var top = limbs[^1] >> 8; top != 0; top >>= 8)
                bodyLength++;
        }
        bytes = new byte[leadingOnes + bodyLength];
        var position = bytes.Length;
        foreach (var limb in limbs)
        {
            var remaining = limb;
            for (var j = 0; j < 8 && position > leadingOnes; j++)
            {
                bytes[--position] = (byte)remaining;
                remaining >>= 8;
            }
        }
        return true;
    }

    static bool TryParseChunk(string text, int start, int digits, out ulong chunk, out ulong chunkBase)
    {
        chunk = 0;
        chunkBase = 1;
        for (var i = 0; i < digits; i++)
        {
            var c = text[start + i];
            var value = c < 128 ? ReverseAlphabet[c] : (sbyte)-1;
            if (value < 0)
                return false;
            chunk = chunk * 58 + (ulong)value;
            chunkBase *= 58;
        }
        return true;
    }

    static void MultiplyAdd(List<ulong> limbs, ulong multiplier, ulong addend)
    {
        var carry = (UInt128)addend;
        for (var i = 0; i < limbs.Count; i++)
        {
            var value = (UInt128)limbs[i] * multiplier + carry;
            limbs[i] = (ulong)value;
            carry = value >> 64;
        }
        while (carry > 0)
        {
            limbs.Add((ulong)carry);
            carry >>= 64;
        }
    }

    static ulong Divide(List<ulong> limbs)
    {
        var remainder = UInt128.Zero;
        for (var i = limbs.Count - 1; i >= 0; i--)
        {
            var value = (remainder << 64) | limbs[i];
            limbs[i] = (ulong)(value / ChunkBase);
            remainder = value % ChunkBase;
        }
        while (limbs.Count > 0 && limbs[^1] == 0)
            limbs.RemoveAt(limbs.Count - 1);
        return (ulong)remainder;
    }
}

/// <summary>Writes state token payload primitives (varint / zigzag / string / bytes).</summary>
public sealed class StateTokenPayloadWriter
{
    readonly List<byte> bytes = [];

    /// <summary>Writes an unsigned LEB128 varint.</summary>
    /// <param name="value">Value to write.</param>
    public void WriteUnsigned(ulong value)
    {
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }
        bytes.Add((byte)value);
    }

    /// <summary>Writes a signed zigzag LEB128 varint.</summary>
    /// <param name="value">Value to write.</param>
    public void WriteSigned(long value)
        => WriteUnsigned((ulong)((value << 1) ^ (value >> 63)));

    /// <summary>Writes a length-prefixed byte array.</summary>
    /// <param name="value">Bytes to write.</param>
    public void WriteBytes(ReadOnlySpan<byte> value)
    {
        WriteUnsigned((ulong)value.Length);
        bytes.AddRange(value);
    }

    /// <summary>Writes a length-prefixed UTF-8 string.</summary>
    /// <param name="value">String to write.</param>
    public void WriteString(string value)
        => WriteBytes(Encoding.UTF8.GetBytes(value));

    /// <summary>Returns the written payload bytes.</summary>
    /// <returns>The payload bytes.</returns>
    public byte[] ToArray() => [.. bytes];
}

/// <summary>Reads state token payload primitives, rejecting overlong or overflowing varints.</summary>
/// <param name="payload">Payload bytes to read.</param>
public sealed class StateTokenPayloadReader(byte[] payload)
{
    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    int position;

    /// <summary>Whether the whole payload has been consumed.</summary>
    public bool AtEnd => position == payload.Length;

    /// <summary>Reads an unsigned LEB128 varint, rejecting non-canonical and overflowing encodings.</summary>
    /// <param name="value">The value read, when successful.</param>
    /// <returns><see langword="true"/> when a valid varint was read.</returns>
    public bool TryReadUnsigned(out ulong value)
    {
        value = 0;
        var shift = 0;
        var count = 0;
        while (true)
        {
            if (position >= payload.Length || count == 10)
                return false;
            var b = payload[position++];
            count++;
            if (count == 10 && b > 1)
                return false; // would overflow 64 bits (also covers a continuation bit)
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                break;
            shift += 7;
        }
        // Reject non-canonical (overlong) encodings: the value must not
        // fit in fewer bytes than were used.
        var minimal = 1;
        for (var rest = value; rest >= 0x80; rest >>= 7)
            minimal++;
        return minimal == count;
    }

    /// <summary>Reads a signed zigzag LEB128 varint.</summary>
    /// <param name="value">The value read, when successful.</param>
    /// <returns><see langword="true"/> when a valid varint was read.</returns>
    public bool TryReadSigned(out long value)
    {
        value = 0;
        if (!TryReadUnsigned(out var encoded))
            return false;
        value = (long)(encoded >> 1) ^ -(long)(encoded & 1);
        return true;
    }

    /// <summary>Reads a length-prefixed byte array.</summary>
    /// <param name="value">The bytes read, when successful.</param>
    /// <returns><see langword="true"/> when a valid byte array was read.</returns>
    public bool TryReadBytes(out byte[] value)
    {
        value = [];
        if (!TryReadUnsigned(out var length) || length > (ulong)(payload.Length - position))
            return false;
        value = payload.AsSpan(position, (int)length).ToArray();
        position += (int)length;
        return true;
    }

    /// <summary>Reads a length-prefixed UTF-8 string, rejecting invalid UTF-8.</summary>
    /// <param name="value">The string read, when successful.</param>
    /// <returns><see langword="true"/> when a valid string was read.</returns>
    public bool TryReadString(out string value)
    {
        value = string.Empty;
        if (!TryReadBytes(out var bytes))
            return false;
        try
        {
            value = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}

/// <summary>A decoded Brainfuck execution state, ready to resume.</summary>
/// <param name="Source">Program source (embedded in the token, or supplied and hash-checked).</param>
/// <param name="Options">Effective syntax options the source was parsed with (the default syntax when the token stored none).</param>
/// <param name="Context">Machine state at the stop point.</param>
/// <param name="Steps">Cumulative executed instruction count.</param>
/// <param name="InputConsumed">Cumulative input bytes consumed.</param>
/// <param name="LastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
/// <param name="InputClosed">Whether the input was declared complete.</param>
public sealed record BrainfuckStateSnapshot(
    string Source,
    BrainfuckOptions Options,
    BrainfuckContext Context,
    long Steps,
    long InputConsumed,
    int LastCommandCode,
    bool InputClosed);

/// <summary>
/// Issues and decodes Brainfuck state tokens: opaque, compressed,
/// base58-encoded snapshots of a <see cref="BrainfuckContext"/> plus
/// cumulative counters, for resuming execution incrementally across
/// calls or processes (MCP <c>brainfuck_step</c>, CLI step).
/// </summary>
public static class BrainfuckStateToken
{
    const int SourceHashLength = 16;

    // Sanity caps for decoded cumulative counters and the tape. The
    // tape cap matches the expanded-payload cap, so restoring a token
    // never allocates more tape than a payload could carry; states
    // past these caps are not issued tokens either (TryIssue reports
    // them unavailable instead of emitting a token TryDecode would
    // reject). The counters can legitimately accumulate past one
    // call's caps across resumes, so they get a generous bound that
    // still keeps requestedSteps arithmetic safe.
    /// <summary>Maximum cumulative step / input-consumed count a token may carry.</summary>
    public const long MaxCumulativeCount = 1_000_000_000_000;
    /// <summary>Maximum tape length a token may carry or restore.</summary>
    public const int MaxTapeLength = StateTokenFormat.MaxPayloadLength;
    /// <summary>Maximum length, in characters, of each stored syntax string.</summary>
    public const int MaxSyntaxLength = 1024;

    /// <summary>
    /// Issues a state token for a continuable state, or reports why the
    /// state cannot be serialized into one within the format limits.
    /// </summary>
    /// <param name="source">Program source (default syntax).</param>
    /// <param name="context">Machine state at the stop point.</param>
    /// <param name="steps">Cumulative executed instruction count.</param>
    /// <param name="inputConsumed">Cumulative input bytes consumed.</param>
    /// <param name="lastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
    /// <param name="inputClosed">Whether the input was declared complete.</param>
    /// <param name="includeSource">Embed the source in the token; when <see langword="false"/>, only a SHA-256 prefix is stored and decoding requires the source.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when issuance was given up.</param>
    /// <param name="unavailableReason">Why issuance was given up, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TryIssue(
        string source,
        BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource,
        out string? token,
        out string? unavailableReason)
        => TryIssue(
            source, new BrainfuckOptions(), context, steps, inputConsumed,
            lastCommandCode, inputClosed, includeSource,
            out token, out unavailableReason);

    /// <summary>
    /// Issues a state token for a continuable state parsed with the
    /// given effective syntax options, or reports why the state cannot
    /// be serialized into one within the format limits. The default
    /// syntax is stored as a flag with no strings; any other syntax
    /// stores all eight strings, including in hash-only tokens, so
    /// decoding can re-parse the source exactly as it was parsed when
    /// the state was captured. Empty syntax strings disable that
    /// command and duplicate strings keep the parser's deterministic
    /// resolution, matching <see cref="BrainfuckSequenceEnumerable"/>;
    /// <see langword="null"/> strings are normalized to empty. Each
    /// syntax string is limited to <see cref="MaxSyntaxLength"/>
    /// characters and must not contain unpaired surrogates, which
    /// UTF-8 storage could not round-trip.
    /// </summary>
    /// <param name="source">Program source, parsed with <paramref name="options"/>.</param>
    /// <param name="options">Effective syntax options the source was parsed with.</param>
    /// <param name="context">Machine state at the stop point.</param>
    /// <param name="steps">Cumulative executed instruction count.</param>
    /// <param name="inputConsumed">Cumulative input bytes consumed.</param>
    /// <param name="lastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
    /// <param name="inputClosed">Whether the input was declared complete.</param>
    /// <param name="includeSource">Embed the source in the token; when <see langword="false"/>, only a SHA-256 prefix of the source is stored (a custom syntax is still stored in full) and decoding requires the source.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when issuance was given up.</param>
    /// <param name="unavailableReason">Why issuance was given up, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TryIssue(
        string source,
        BrainfuckOptions options,
        BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource,
        out string? token,
        out string? unavailableReason)
    {
        token = null;
        unavailableReason = null;
        var tape = context.Stack;
        var fullTapeLength = tape.IsDefault ? 0 : tape.Length;
        if (fullTapeLength < 1
            || fullTapeLength > MaxTapeLength
            || context.StackIndex < 0
            || context.StackIndex >= fullTapeLength
            || steps < 0
            || steps > MaxCumulativeCount
            || inputConsumed < 0
            || inputConsumed > MaxCumulativeCount)
        {
            unavailableReason = "The state exceeds the limits for a state token.";
            return false;
        }
        var syntax = SyntaxStrings(options);
        if (!IsValidSyntax(syntax))
        {
            unavailableReason = "The syntax options cannot be serialized into a state token.";
            return false;
        }
        var tapeLength = fullTapeLength;
        while (tapeLength > 0 && tape[tapeLength - 1] == 0)
            tapeLength--;

        var writer = new StateTokenPayloadWriter();
        if (includeSource)
            writer.WriteString(source);
        else
            writer.WriteBytes(SourceHash(source));
        var isDefaultSyntax = IsDefaultSyntax(syntax);
        writer.WriteUnsigned(isDefaultSyntax ? 0UL : 1UL);
        if (!isDefaultSyntax)
        {
            foreach (var syntaxString in syntax)
                writer.WriteString(syntaxString);
        }
        writer.WriteSigned(context.SequencesIndex);
        writer.WriteSigned(context.StackIndex);
        writer.WriteSigned(steps);
        writer.WriteSigned(inputConsumed);
        writer.WriteSigned(lastCommandCode);
        writer.WriteSigned(fullTapeLength);
        writer.WriteUnsigned(inputClosed ? 1UL : 0UL);
        writer.WriteBytes(tape.AsSpan()[..tapeLength]);
        var payload = writer.ToArray();

        if (payload.Length > StateTokenFormat.MaxPayloadLength)
        {
            unavailableReason = "The state is too large to serialize into a state token.";
            return false;
        }
        var envelope = StateTokenFormat.EncodeEnvelope(
            StateTokenFormat.BrainfuckLanguageTag, includeSource, payload);
        // Base58 expands bytes by log(256)/log(58) ~= 1.3657, so a
        // 732,000-byte envelope encodes to at most 999,662 characters,
        // inside the token length limit. Reject larger envelopes
        // before the quadratic base conversion; a state whose envelope
        // is just past the bound might have fit, which is accepted as
        // part of the size limit.
        if (envelope.Length > 732_000)
        {
            unavailableReason = "The state is too large to serialize into a state token.";
            return false;
        }
        token = Base58.Encode(envelope);
        return true;
    }

    /// <summary>
    /// Decodes a state token, resolving the source from the token or
    /// from <paramref name="suppliedSource"/> (required and hash-checked
    /// for hash-only tokens, checked for equality when also supplied
    /// with an embedded source). The syntax stored in the token (or
    /// the default syntax when none was stored) is returned in the
    /// snapshot and used to re-parse the source; hash-only tokens
    /// still carry a custom syntax in full, so only the source needs
    /// to be supplied again.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available.</param>
    /// <param name="snapshot">Decoded state, or <see langword="null"/> when decoding fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token decoded to a valid state.</returns>
    public static bool TryDecode(
        string token,
        string? suppliedSource,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
        => TryDecode(
            token, suppliedSource, allowCustomSyntax: true,
            maxSourceLength: int.MaxValue, out snapshot, out error);

    /// <summary>
    /// Decodes a state token under caller constraints, rejecting a
    /// custom syntax or an over-length source before the source is
    /// re-parsed. Hosts with tighter limits than the token format
    /// (for example the MCP server's default-syntax-only tools and
    /// source length cap) use this so a crafted token cannot make
    /// them re-parse a large source under a custom syntax only to
    /// reject it afterwards.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available.</param>
    /// <param name="allowCustomSyntax">Whether a token carrying a custom syntax may decode.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters.</param>
    /// <param name="snapshot">Decoded state, or <see langword="null"/> when decoding fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token decoded to a valid state.</returns>
    public static bool TryDecode(
        string token,
        string? suppliedSource,
        bool allowCustomSyntax,
        int maxSourceLength,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
    {
        snapshot = null;
        error = string.Empty;
        if (!StateTokenFormat.TryDecode(
                token,
                StateTokenFormat.BrainfuckLanguageTag,
                out var payload,
                out var sourceEmbedded,
                out var formatError))
        {
            error = formatError switch
            {
                StateTokenError.VersionMismatch => "The state token version is not supported.",
                StateTokenError.LanguageMismatch => "The state token is for a different language.",
                StateTokenError.LimitExceeded => "The state token exceeds the size limit.",
                _ => "The state token is malformed.",
            };
            return false;
        }

        var reader = new StateTokenPayloadReader(payload);
        string source;
        if (sourceEmbedded)
        {
            if (!reader.TryReadString(out source))
            {
                error = "The state token is malformed.";
                return false;
            }
            if (suppliedSource is not null && suppliedSource != source)
            {
                error = "source does not match the source embedded in the state token.";
                return false;
            }
        }
        else
        {
            if (!reader.TryReadBytes(out var hash) || hash.Length != SourceHashLength)
            {
                error = "The state token is malformed.";
                return false;
            }
            if (suppliedSource is null)
            {
                error = "source is required because the state token does not embed it.";
                return false;
            }
            if (!CryptographicOperations.FixedTimeEquals(hash, SourceHash(suppliedSource)))
            {
                error = "source does not match the state token.";
                return false;
            }
            source = suppliedSource;
        }
        if (source.Length > maxSourceLength)
        {
            error = "The state token exceeds the size limit.";
            return false;
        }
        if (!TryReadSyntax(reader, out var options))
        {
            error = "The state token is malformed.";
            return false;
        }
        if (!allowCustomSyntax && options != new BrainfuckOptions())
        {
            error = "The state token uses a custom syntax, which is not supported.";
            return false;
        }
        if (!reader.TryReadSigned(out var sequencesIndex)
            || !reader.TryReadSigned(out var stackIndex)
            || !reader.TryReadSigned(out var steps)
            || !reader.TryReadSigned(out var inputConsumed)
            || !reader.TryReadSigned(out var lastCommandCode)
            || !reader.TryReadSigned(out var tapeLength)
            || !reader.TryReadUnsigned(out var inputClosed)
            || !reader.TryReadBytes(out var tape)
            || !reader.AtEnd)
        {
            error = "The state token is malformed.";
            return false;
        }

        var sequences = new BrainfuckSequenceEnumerable(source, options)
            .Select(static v => v.Sequence)
            .ToArray()
            .AsMemory();
        // A continuable state always has a next instruction, a pointer
        // inside the tape, and a trimmed tape no longer than the full
        // tape; anything else was not issued by TryIssue.
        if (sequencesIndex < 0 || sequencesIndex >= sequences.Length
            || tapeLength < 1 || tapeLength > MaxTapeLength
            || stackIndex < 0 || stackIndex >= tapeLength
            || tape.Length > tapeLength
            || steps < 0 || steps > MaxCumulativeCount
            || inputConsumed < 0 || inputConsumed > MaxCumulativeCount
            || lastCommandCode < -1 || lastCommandCode > (int)BrainfuckSequence.End
            || inputClosed > 1)
        {
            error = "The state token is malformed.";
            return false;
        }

        var restoredTape = new byte[(int)tapeLength];
        tape.CopyTo(restoredTape, 0);
        var context = new BrainfuckContext(
            sequences,
            ImmutableCollectionsMarshal.AsImmutableArray(restoredTape),
            (int)sequencesIndex,
            (int)stackIndex);
        snapshot = new BrainfuckStateSnapshot(
            source, options, context, steps, inputConsumed,
            (int)lastCommandCode, inputClosed == 1);
        return true;
    }

    // Reads the custom-syntax flag and, when set, the eight syntax
    // strings in BrainfuckOptions order. A stored syntax must be a
    // valid non-default syntax: TryIssue omits the default syntax, so
    // storing it explicitly is not a token TryIssue would emit.
    static bool TryReadSyntax(StateTokenPayloadReader reader, out BrainfuckOptions options)
    {
        options = new BrainfuckOptions();
        if (!reader.TryReadUnsigned(out var customSyntax) || customSyntax > 1)
            return false;
        if (customSyntax == 0)
            return true;
        var syntax = new string[8];
        for (var i = 0; i < syntax.Length; i++)
        {
            if (!reader.TryReadString(out syntax[i]))
                return false;
        }
        if (!IsValidSyntax(syntax) || IsDefaultSyntax(syntax))
            return false;
        options = new BrainfuckOptions(
            syntax[0], syntax[1], syntax[2], syntax[3],
            syntax[4], syntax[5], syntax[6], syntax[7]);
        return true;
    }

    static string[] SyntaxStrings(BrainfuckOptions options) =>
    [
        options.IncrementPointer ?? string.Empty,
        options.DecrementPointer ?? string.Empty,
        options.IncrementCurrent ?? string.Empty,
        options.DecrementCurrent ?? string.Empty,
        options.Output ?? string.Empty,
        options.Input ?? string.Empty,
        options.Begin ?? string.Empty,
        options.End ?? string.Empty,
    ];

    static bool IsDefaultSyntax(string[] syntax) => syntax.SequenceEqual(
    [
        BrainfuckOptionsDefault.IncrementPointer,
        BrainfuckOptionsDefault.DecrementPointer,
        BrainfuckOptionsDefault.IncrementCurrent,
        BrainfuckOptionsDefault.DecrementCurrent,
        BrainfuckOptionsDefault.Output,
        BrainfuckOptionsDefault.Input,
        BrainfuckOptionsDefault.Begin,
        BrainfuckOptionsDefault.End,
    ]);

    // The parser itself imposes no syntax constraints beyond treating
    // an empty string as a disabled command (duplicates and prefixes
    // resolve deterministically by length, then declaration order),
    // so token validation only adds the storage limits: a per-string
    // length cap, bounding re-parse cost on decode, and well-formed
    // UTF-16, which UTF-8 storage can round-trip exactly.
    static bool IsValidSyntax(string[] syntax)
    {
        foreach (var syntaxString in syntax)
        {
            if (syntaxString.Length > MaxSyntaxLength || HasUnpairedSurrogate(syntaxString))
                return false;
        }
        return true;
    }

    static bool HasUnpairedSurrogate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    return true;
                i++;
            }
            else if (char.IsLowSurrogate(value[i]))
            {
                return true;
            }
        }
        return false;
    }

    static byte[] SourceHash(string source)
        => SHA256.HashData(Encoding.UTF8.GetBytes(source)).AsSpan(0, SourceHashLength).ToArray();
}

#endif
