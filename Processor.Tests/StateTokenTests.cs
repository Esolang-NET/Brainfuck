#if NET10_0_OR_GREATER
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Esolang.Brainfuck.Processor.Tests;

public class StateTokenTests
{
    // ---------- envelope codec ----------

    [Test]
    public async Task Base58_KnownVectorsAndRoundTrips()
    {
        await Assert.That(Base58.Encode([])).IsEqualTo(string.Empty);
        await Assert.That(Base58.Encode([0])).IsEqualTo("1");
        await Assert.That(Base58.Encode([0, 0, 0])).IsEqualTo("111");
        await Assert.That(Base58.Encode([0, 0, 1])).IsEqualTo("112");
        await Assert.That(Base58.Encode(Encoding.ASCII.GetBytes("Hello World!")))
            .IsEqualTo("2NEpo7TZRRrLZSi2U");

        await Assert.That(Base58.TryDecode("111", out var zeros)).IsTrue();
        await Assert.That(zeros.SequenceEqual(new byte[] { 0, 0, 0 })).IsTrue();
        await Assert.That(Base58.TryDecode("2NEpo7TZRRrLZSi2U", out var hello)).IsTrue();
        await Assert.That(Encoding.ASCII.GetString(hello)).IsEqualTo("Hello World!");

        await Assert.That(Base58.TryDecode(string.Empty, out _)).IsFalse();
        await Assert.That(Base58.TryDecode("0", out _)).IsFalse();
        // Invalid character past the first ten-digit chunk.
        await Assert.That(Base58.TryDecode("22222222220", out _)).IsFalse();
        await Assert.That(Base58.TryDecode("あ", out _)).IsFalse();

        var random = new Random(7);
        foreach (var length in new[] { 1, 2, 9, 10, 11, 57, 100, 1000 })
        {
            var bytes = new byte[length];
            random.NextBytes(bytes);
            bytes[0] = 0; // exercise leading zero handling too
            var encoded = Base58.Encode(bytes);
            await Assert.That(Base58.TryDecode(encoded, out var decoded)).IsTrue();
            await Assert.That(decoded.SequenceEqual(bytes)).IsTrue();
        }
    }

    [Test]
    public async Task Crc32_KnownVector()
    {
        await Assert.That(StateTokenFormat.Crc32(Encoding.ASCII.GetBytes("123456789")))
            .IsEqualTo(0xCBF43926u);
        await Assert.That(StateTokenFormat.Crc32([])).IsEqualTo(0u);
    }

    [Test]
    public async Task Envelope_CompressionSelectionAndRoundTrip()
    {
        // Tiny payload: compression framing only grows it.
        var tiny = StateTokenFormat.Encode(1, sourceEmbedded: true, [1, 2, 3]);
        await Assert.That(CompressionOf(tiny)).IsEqualTo(0);
        await Assert.That(StateTokenFormat.TryDecode(tiny, 1, out var tinyPayload, out var tinyEmbedded, out _)).IsTrue();
        await Assert.That(tinyPayload.SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
        await Assert.That(tinyEmbedded).IsTrue();

        // Small repetitive payload: raw Deflate wins.
        var small = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("abcd", 50)));
        var smallToken = StateTokenFormat.Encode(1, sourceEmbedded: false, small);
        await Assert.That(CompressionOf(smallToken)).IsEqualTo(1);
        await Assert.That(StateTokenFormat.TryDecode(smallToken, 1, out var smallPayload, out var smallEmbedded, out _)).IsTrue();
        await Assert.That(smallPayload.SequenceEqual(small)).IsTrue();
        await Assert.That(smallEmbedded).IsFalse();

        // Large repetitive payload: Brotli wins.
        var large = Encoding.ASCII.GetBytes(string.Concat(
            Enumerable.Repeat("the quick brown fox jumps over the lazy dog. ", 3000)));
        var largeToken = StateTokenFormat.Encode(1, sourceEmbedded: true, large);
        await Assert.That(CompressionOf(largeToken)).IsEqualTo(2);
        await Assert.That(StateTokenFormat.TryDecode(largeToken, 1, out var largePayload, out _, out _)).IsTrue();
        await Assert.That(largePayload.SequenceEqual(large)).IsTrue();

        // Incompressible payload still round-trips.
        var random = new byte[5000];
        new Random(99).NextBytes(random);
        var randomToken = StateTokenFormat.Encode(1, sourceEmbedded: false, random);
        await Assert.That(StateTokenFormat.TryDecode(randomToken, 1, out var randomPayload, out _, out _)).IsTrue();
        await Assert.That(randomPayload.SequenceEqual(random)).IsTrue();
    }

    [Test]
    public async Task Envelope_RejectsInvalidTokens()
    {
        await Assert.That(TryDecodeError(new string('1', StateTokenFormat.MaxTokenLength + 1)))
            .IsEqualTo(StateTokenError.LimitExceeded);
        await Assert.That(TryDecodeError("1")).IsEqualTo(StateTokenError.Malformed);
        // Bad magic.
        await Assert.That(TryDecodeError(CraftToken((byte)'X', (byte)'S', 1, 1, 0, [1])))
            .IsEqualTo(StateTokenError.Malformed);
        // Unsupported version.
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 2, 1, 0, [1])))
            .IsEqualTo(StateTokenError.VersionMismatch);
        // Other language.
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 1, 2, 0, [1])))
            .IsEqualTo(StateTokenError.LanguageMismatch);
        // Unknown flag bit.
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 1, 1, 0x08, [1])))
            .IsEqualTo(StateTokenError.Malformed);
        // Unknown compression value 3.
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 1, 1, 3, [1])))
            .IsEqualTo(StateTokenError.Malformed);
        // CRC mismatch.
        var good = CraftToken((byte)'E', (byte)'S', 1, 1, 0, [1, 2, 3]);
        await Assert.That(Base58.TryDecode(good, out var goodBytes)).IsTrue();
        goodBytes[^1] ^= 0xFF;
        await Assert.That(TryDecodeError(Base58.Encode(goodBytes)))
            .IsEqualTo(StateTokenError.Malformed);
        // Corrupt compressed payloads with a valid CRC.
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 1, 1, 1, [0xFF, 0xFF, 0xFF, 0xFF])))
            .IsEqualTo(StateTokenError.Malformed);
        await Assert.That(TryDecodeError(CraftToken((byte)'E', (byte)'S', 1, 1, 2, [0xFF, 0xFF, 0xFF, 0xFF])))
            .IsEqualTo(StateTokenError.Malformed);
    }

    [Test]
    public async Task Envelope_DecompressedPayloadOverLimit_IsRejected()
    {
        var token = StateTokenFormat.Encode(
            1, sourceEmbedded: true, new byte[StateTokenFormat.MaxPayloadLength + 1]);
        await Assert.That(TryDecodeError(token)).IsEqualTo(StateTokenError.LimitExceeded);
    }

    // ---------- payload primitives ----------

    [Test]
    public async Task PayloadPrimitives_RoundTrip()
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteUnsigned(0);
        writer.WriteUnsigned(127);
        writer.WriteUnsigned(128);
        writer.WriteUnsigned(ulong.MaxValue);
        writer.WriteSigned(0);
        writer.WriteSigned(-1);
        writer.WriteSigned(long.MaxValue);
        writer.WriteSigned(long.MinValue);
        writer.WriteString("やあ");
        writer.WriteBytes([9, 8, 7]);

        var reader = new StateTokenPayloadReader(writer.ToArray());
        await Assert.That(reader.TryReadUnsigned(out var u0) && u0 == 0).IsTrue();
        await Assert.That(reader.TryReadUnsigned(out var u1) && u1 == 127).IsTrue();
        await Assert.That(reader.TryReadUnsigned(out var u2) && u2 == 128).IsTrue();
        await Assert.That(reader.TryReadUnsigned(out var u3) && u3 == ulong.MaxValue).IsTrue();
        await Assert.That(reader.TryReadSigned(out var s0) && s0 == 0).IsTrue();
        await Assert.That(reader.TryReadSigned(out var s1) && s1 == -1).IsTrue();
        await Assert.That(reader.TryReadSigned(out var s2) && s2 == long.MaxValue).IsTrue();
        await Assert.That(reader.TryReadSigned(out var s3) && s3 == long.MinValue).IsTrue();
        await Assert.That(reader.TryReadString(out var text) && text == "やあ").IsTrue();
        await Assert.That(reader.TryReadBytes(out var bytes) && bytes.SequenceEqual(new byte[] { 9, 8, 7 })).IsTrue();
        await Assert.That(reader.AtEnd).IsTrue();
    }

    [Test]
    public async Task PayloadPrimitives_RejectMalformed()
    {
        // Overlong (non-canonical) varint.
        await Assert.That(new StateTokenPayloadReader([0x80, 0x00]).TryReadUnsigned(out _)).IsFalse();
        // Truncated varint.
        await Assert.That(new StateTokenPayloadReader([0x80]).TryReadUnsigned(out _)).IsFalse();
        await Assert.That(new StateTokenPayloadReader([]).TryReadUnsigned(out _)).IsFalse();
        // Overflowing varint (tenth byte above 1).
        await Assert.That(new StateTokenPayloadReader(
            [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02]).TryReadUnsigned(out _)).IsFalse();
        // Eleven-byte varint.
        await Assert.That(new StateTokenPayloadReader(
            [0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x01]).TryReadUnsigned(out _)).IsFalse();
        await Assert.That(new StateTokenPayloadReader([]).TryReadSigned(out _)).IsFalse();

        var lengthWriter = new StateTokenPayloadWriter();
        lengthWriter.WriteUnsigned(100);
        await Assert.That(new StateTokenPayloadReader(lengthWriter.ToArray()).TryReadBytes(out _)).IsFalse();

        var invalidUtf8 = new StateTokenPayloadWriter();
        invalidUtf8.WriteBytes([0xFF]);
        await Assert.That(new StateTokenPayloadReader(invalidUtf8.ToArray()).TryReadString(out _)).IsFalse();
    }

    // ---------- Brainfuck payload validation ----------

    [Test]
    public async Task BrainfuckToken_ValidPayload_DecodesSnapshot()
    {
        var token = CraftBrainfuckToken(source: "++>+.", sequencesIndex: 3, stackIndex: 1,
            steps: 42, inputConsumed: 7, lastCommandCode: 0, tapeLength: 2, tape: [2, 1]);
        await Assert.That(BrainfuckStateToken.TryDecode(token, null, out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Source).IsEqualTo("++>+.");
        await Assert.That(decoded.Steps).IsEqualTo(42);
        await Assert.That(decoded.InputConsumed).IsEqualTo(7);
        await Assert.That(decoded.LastCommandCode).IsEqualTo(0);
        await Assert.That(decoded.Context.SequencesIndex).IsEqualTo(3);
        await Assert.That(decoded.Context.StackIndex).IsEqualTo(1);
        await Assert.That(decoded.Context.Stack.SequenceEqual(new byte[] { 2, 1 })).IsTrue();
        await Assert.That(decoded.InputClosed).IsFalse();
    }

    [Test]
    public async Task BrainfuckToken_TruncatedPayloads_AreMalformed()
    {
        // Cut the payload after each successive field.
        for (var fields = 0; fields <= 8; fields++)
        {
            var writer = new StateTokenPayloadWriter();
            if (fields >= 1) writer.WriteString("++");
            if (fields >= 2) writer.WriteSigned(0);
            if (fields >= 3) writer.WriteSigned(0);
            if (fields >= 4) writer.WriteSigned(0);
            if (fields >= 5) writer.WriteSigned(0);
            if (fields >= 6) writer.WriteSigned(-1);
            if (fields >= 7) writer.WriteSigned(1);
            if (fields >= 8) writer.WriteUnsigned(0);
            // The tape field is always missing in this loop.
            var token = StateTokenFormat.Encode(1, sourceEmbedded: true, writer.ToArray());
            await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var error)).IsFalse();
            await Assert.That(error).Contains("malformed");
        }

        // Trailing surplus byte after a complete payload.
        var complete = new StateTokenPayloadWriter();
        complete.WriteString("++");
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(-1);
        complete.WriteSigned(1);
        complete.WriteUnsigned(0);
        complete.WriteBytes([0]);
        var trailing = StateTokenFormat.Encode(
            1, sourceEmbedded: true, [.. complete.ToArray(), 0x2A]);
        await Assert.That(BrainfuckStateToken.TryDecode(trailing, null, out _, out var trailingError)).IsFalse();
        await Assert.That(trailingError).Contains("malformed");
    }

    [Test]
    public async Task BrainfuckToken_OutOfRangeFields_AreMalformed()
    {
        var cases = new[]
        {
            CraftBrainfuckToken(sequencesIndex: -1),
            CraftBrainfuckToken(sequencesIndex: 2), // completed state, never issued
            CraftBrainfuckToken(tapeLength: 0),
            CraftBrainfuckToken(tapeLength: BrainfuckStateToken.MaxTapeLength + 1L),
            CraftBrainfuckToken(stackIndex: -1),
            CraftBrainfuckToken(stackIndex: 1), // pointer outside tapeLength 1
            CraftBrainfuckToken(tapeLength: 1, tape: [1, 2]), // trimmed longer than full
            CraftBrainfuckToken(steps: -1),
            CraftBrainfuckToken(steps: BrainfuckStateToken.MaxCumulativeCount + 1),
            CraftBrainfuckToken(inputConsumed: -1),
            CraftBrainfuckToken(inputConsumed: BrainfuckStateToken.MaxCumulativeCount + 1),
            CraftBrainfuckToken(lastCommandCode: -2),
            CraftBrainfuckToken(lastCommandCode: 9),
            CraftBrainfuckToken(inputClosed: 2),
        };
        foreach (var token in cases)
        {
            await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var error)).IsFalse();
            await Assert.That(error).Contains("malformed");
        }
    }

    [Test]
    public async Task BrainfuckToken_SourceResolutionErrors()
    {
        // Hash field of the wrong length.
        var badHash = new StateTokenPayloadWriter();
        badHash.WriteBytes([1, 2, 3]);
        var badHashToken = StateTokenFormat.Encode(1, sourceEmbedded: false, badHash.ToArray());
        await Assert.That(BrainfuckStateToken.TryDecode(badHashToken, "++", out _, out var badHashError)).IsFalse();
        await Assert.That(badHashError).Contains("malformed");

        // Version mismatch and size limit surface distinctly.
        var versionToken = CraftToken((byte)'E', (byte)'S', 2, 1, 0, [1]);
        await Assert.That(BrainfuckStateToken.TryDecode(versionToken, null, out _, out var versionError)).IsFalse();
        await Assert.That(versionError).Contains("version");

        var huge = new string('1', StateTokenFormat.MaxTokenLength + 1);
        await Assert.That(BrainfuckStateToken.TryDecode(huge, null, out _, out var hugeError)).IsFalse();
        await Assert.That(hugeError).Contains("size limit");
    }

    [Test]
    public async Task BrainfuckToken_TryIssueLimits()
    {
        var sequences = new BrainfuckSequence[] { BrainfuckSequence.IncrementCurrent }.AsMemory();

        // Payload itself over the expanded-payload limit (dense tape
        // plus a maximum-length embedded source).
        var denseTape = new byte[16_000_000];
        Array.Fill(denseTape, (byte)1);
        var denseContext = new Processor.BrainfuckContext(
            sequences, ImmutableArray.Create(denseTape), 0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            new string('+', 1_000_000), denseContext, 1, 0, 3,
            inputClosed: false, includeSource: true,
            out var denseToken, out var denseReason)).IsFalse();
        await Assert.That(denseToken).IsNull();
        await Assert.That(denseReason ?? string.Empty).Contains("too large");

        // Tape past the tape-length cap, and pointer outside the tape:
        // reported unavailable instead of issuing an unresumable token.
        var longTapeContext = new Processor.BrainfuckContext(
            sequences,
            ImmutableArray.Create(new byte[BrainfuckStateToken.MaxTapeLength + 1]),
            0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+", longTapeContext, 1, 0, 3, inputClosed: false, includeSource: false,
            out var longTapeToken, out var longTapeReason)).IsFalse();
        await Assert.That(longTapeToken).IsNull();
        await Assert.That(longTapeReason ?? string.Empty).Contains("limits");

        foreach (var stackIndex in new[] { -1, 5 })
        {
            var badPointerContext = new Processor.BrainfuckContext(
                sequences, [0], 0, stackIndex);
            await Assert.That(BrainfuckStateToken.TryIssue(
                "+", badPointerContext, 1, 0, 3, inputClosed: false, includeSource: false,
                out var badPointerToken, out var badPointerReason)).IsFalse();
            await Assert.That(badPointerToken).IsNull();
            await Assert.That(badPointerReason ?? string.Empty).Contains("limits");
        }

        // Payload fits, but the encoded token exceeds the token limit.
        var randomTape = new byte[800_000];
        new Random(1234).NextBytes(randomTape);
        var randomContext = new Processor.BrainfuckContext(
            sequences, ImmutableArray.Create(randomTape), 0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+", randomContext, 1, 0, 3, inputClosed: false, includeSource: false,
            out var randomToken, out var randomReason)).IsFalse();
        await Assert.That(randomToken).IsNull();
        await Assert.That(randomReason ?? string.Empty).Contains("too large");
    }

    [Test]
    public async Task BrainfuckToken_HashOnlyPayload_DecodesWithSource()
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteBytes(SourceHashPrefix("++"));
        writer.WriteSigned(1);
        writer.WriteSigned(0);
        writer.WriteSigned(5);
        writer.WriteSigned(0);
        writer.WriteSigned(3);
        writer.WriteSigned(1);
        writer.WriteUnsigned(1);
        writer.WriteBytes([2]);
        var token = StateTokenFormat.Encode(1, sourceEmbedded: false, writer.ToArray());

        await Assert.That(BrainfuckStateToken.TryDecode(token, "++", out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Source).IsEqualTo("++");
        await Assert.That(decoded.Steps).IsEqualTo(5);
        await Assert.That(decoded.InputClosed).IsTrue();

        await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var missingError)).IsFalse();
        await Assert.That(missingError).Contains("source is required");
        await Assert.That(BrainfuckStateToken.TryDecode(token, "+-", out _, out var mismatchError)).IsFalse();
        await Assert.That(mismatchError).Contains("does not match");
    }


    [Test]
    public async Task Base58_ChunkBoundaryValues_RoundTrip()
    {
        // Values around 58^10 exercise interior zero-padded chunks.
        foreach (var original in new[]
        {
            430_804_206_899_405_823UL, // 58^10 - 1
            430_804_206_899_405_824UL, // 58^10
            430_804_206_899_405_825UL, // 58^10 + 1
            ulong.MaxValue,
        })
        {
            var value = original;
            var bytes = new byte[8];
            for (var i = 7; i >= 0; i--)
            {
                bytes[i] = (byte)value;
                value >>= 8;
            }
            var encoded = Base58.Encode(bytes);
            await Assert.That(Base58.TryDecode(encoded, out var decoded)).IsTrue();
            await Assert.That(decoded.SequenceEqual(bytes.SkipWhile(b => b == 0))).IsTrue();
        }
        await Assert.That(Base58.TryDecode("1110", out _)).IsFalse();
    }

    [Test]
    public async Task Envelope_DeflatePayloadOverLimit_IsRejected()
    {
        using var compressed = new MemoryStream();
        using (var deflater = new System.IO.Compression.DeflateStream(
            compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            deflater.Write(new byte[StateTokenFormat.MaxPayloadLength + 1]);
        var token = CraftToken((byte)'E', (byte)'S', 1, 1, 1, compressed.ToArray());
        await Assert.That(TryDecodeError(token)).IsEqualTo(StateTokenError.LimitExceeded);
    }

    // ---------- helpers ----------

    static int CompressionOf(string token)
    {
        if (!Base58.TryDecode(token, out var bytes))
            throw new InvalidOperationException("token did not decode");
        return bytes[4] & 0b11;
    }

    static StateTokenError TryDecodeError(string token)
    {
        StateTokenFormat.TryDecode(token, 1, out _, out _, out var error);
        return error;
    }

    static string CraftToken(byte magic0, byte magic1, byte version, byte language, byte flags, byte[] payload)
    {
        var bytes = new byte[5 + payload.Length + 4];
        bytes[0] = magic0;
        bytes[1] = magic1;
        bytes[2] = version;
        bytes[3] = language;
        bytes[4] = flags;
        payload.CopyTo(bytes, 5);
        var crc = StateTokenFormat.Crc32(bytes.AsSpan(0, 5 + payload.Length));
        bytes[^4] = (byte)crc;
        bytes[^3] = (byte)(crc >> 8);
        bytes[^2] = (byte)(crc >> 16);
        bytes[^1] = (byte)(crc >> 24);
        return Base58.Encode(bytes);
    }

    static string CraftBrainfuckToken(
        string source = "++",
        long sequencesIndex = 0,
        long stackIndex = 0,
        long steps = 0,
        long inputConsumed = 0,
        long lastCommandCode = -1,
        long tapeLength = 1,
        ulong inputClosed = 0,
        byte[]? tape = null)
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteString(source);
        writer.WriteSigned(sequencesIndex);
        writer.WriteSigned(stackIndex);
        writer.WriteSigned(steps);
        writer.WriteSigned(inputConsumed);
        writer.WriteSigned(lastCommandCode);
        writer.WriteSigned(tapeLength);
        writer.WriteUnsigned(inputClosed);
        writer.WriteBytes(tape ?? [0]);
        return StateTokenFormat.Encode(1, sourceEmbedded: true, writer.ToArray());
    }

    // Referenced so the hash-only payload shape stays documented in tests:
    // 16-byte prefix of the SHA-256 of the source UTF-8 bytes.
    static byte[] SourceHashPrefix(string source)
        => SHA256.HashData(Encoding.UTF8.GetBytes(source)).AsSpan(0, 16).ToArray();
}

#endif
