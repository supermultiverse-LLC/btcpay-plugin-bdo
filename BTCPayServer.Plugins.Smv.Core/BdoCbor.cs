using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// Deterministic CBOR serializer for BDO Representations (CBOR epic Phase 1,
/// 2026-08-30) plus, since Phase 2 (RFC-PLUGIN-016), the strict decoder;
/// <see cref="BdoObject"/> builds the canonical object on top of both.
///
/// Implements exactly the subset the STAS profiles use, per:
///   urn:stas:profile:bdo-representation      0.2.0  (slot schemas, value kinds)
///   urn:stas:profile:bdo-serialization-cbor  0.2.0  (deterministic CBOR, RFC 8949 §4.2)
///   urn:stas:profile:bdo-encoding-cbor       0.1.0  (identity encoding)
///
/// Rules (mirroring stas-standard/reference/test-vectors/generate.mjs, the
/// canonical reference implementation):
///   uint   → major 0, shortest head form; only non-negative integers exist
///   text   → major 3, definite length, UTF-8, NFC-normalized HERE
///   octets → major 2, definite length, byte-preserved (extension payloads
///            ride through opaque, whatever their content)
///   list   → major 4, definite length, order preserved
///   map    → major 5, text keys, entries sorted BYTEWISE by their encoded
///            keys (RFC 8949 §4.2.1); a null dictionary value means ABSENT —
///            the entry is omitted (the C# stand-in for JS `undefined`)
///   floats, tags, indefinite lengths, negatives: outside the profiles → throw
///
/// Acceptance: byte-exact against the 6 FROZEN vectors in
/// stas-standard/reference/test-vectors/vectors.json — enforced by
/// BdoCborTests. The TypeScript twin lives in the PWA repo at
/// supabase/functions/_shared/bdoCbor.ts; both matching the same frozen hex
/// is the cross-verification.
/// </summary>
public static class BdoCbor
{
    /// <summary>Deterministic CBOR encoding of a BDO Representation (or any sub-value).</summary>
    public static byte[] Encode(object? value)
    {
        var buf = new List<byte>(256);
        EncodeInto(buf, value);
        return buf.ToArray();
    }

    private static void EncodeInto(List<byte> buf, object? value)
    {
        switch (value)
        {
            case int i:
                if (i < 0) throw new ArgumentException("only unsigned integers are used by the profiles");
                Head(buf, 0, (ulong)i);
                return;
            case long l:
                if (l < 0) throw new ArgumentException("only unsigned integers are used by the profiles");
                Head(buf, 0, (ulong)l);
                return;
            case uint u:
                Head(buf, 0, u);
                return;
            case ulong ul:
                Head(buf, 0, ul);
                return;
            case string s:
            {
                var bytes = Encoding.UTF8.GetBytes(s.Normalize(NormalizationForm.FormC));
                Head(buf, 3, (ulong)bytes.Length);
                buf.AddRange(bytes);
                return;
            }
            case byte[] octets:
                Head(buf, 2, (ulong)octets.Length);
                buf.AddRange(octets);
                return;
            case IReadOnlyDictionary<string, object?> map:
                EncodeMap(buf, map);
                return;
            case IDictionary dict:
            {
                // Tolerate plain Dictionary<string, object> initializers.
                var converted = new Dictionary<string, object?>();
                foreach (DictionaryEntry e in dict)
                {
                    if (e.Key is not string key)
                        throw new ArgumentException("map keys must be text (profiles)");
                    converted[key] = e.Value;
                }
                EncodeMap(buf, converted);
                return;
            }
            case IEnumerable list:
            {
                var items = new List<byte[]>();
                foreach (var item in list) items.Add(Encode(item));
                Head(buf, 4, (ulong)items.Count);
                foreach (var item in items) buf.AddRange(item);
                return;
            }
            default:
                throw new ArgumentException($"unsupported value: {value ?? "null"}");
        }
    }

    private static void EncodeMap(List<byte> buf, IEnumerable<KeyValuePair<string, object?>> map)
    {
        var entries = new List<(byte[] Key, byte[] Value)>();
        foreach (var (k, v) in map)
        {
            if (v is null) continue; // absent, never null/empty
            entries.Add((Encode(k), Encode(v)));
        }
        entries.Sort((a, b) => CompareBytes(a.Key, b.Key));
        Head(buf, 5, (ulong)entries.Count);
        foreach (var (key, val) in entries)
        {
            buf.AddRange(key);
            buf.AddRange(val);
        }
    }

    private static void Head(List<byte> buf, int major, ulong n)
    {
        if (n < 24)
        {
            buf.Add((byte)((major << 5) | (int)n));
        }
        else if (n < 0x100)
        {
            buf.Add((byte)((major << 5) | 24));
            buf.Add((byte)n);
        }
        else if (n < 0x10000)
        {
            buf.Add((byte)((major << 5) | 25));
            buf.Add((byte)(n >> 8));
            buf.Add((byte)n);
        }
        else if (n < 0x1_0000_0000)
        {
            buf.Add((byte)((major << 5) | 26));
            buf.Add((byte)(n >> 24));
            buf.Add((byte)(n >> 16));
            buf.Add((byte)(n >> 8));
            buf.Add((byte)n);
        }
        else
        {
            throw new ArgumentException("value too large for the profiles' subset");
        }
    }

    /// <summary>Bytewise lexicographic compare (RFC 8949 §4.2.1 key ordering).</summary>
    internal static int CompareBytes(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var len = Math.Min(a.Length, b.Length);
        for (var i = 0; i < len; i++)
        {
            if (a[i] != b[i]) return a[i] - b[i];
        }
        return a.Length - b.Length;
    }

    // ── Strict decoder (CBOR epic Phase 2, RFC-PLUGIN-016) ──────────────────
    //
    // Accepts ONLY bytes Encode could have produced: the same five value
    // kinds, shortest heads, definite lengths, text map keys in strictly
    // ascending bytewise order (so no duplicates), valid UTF-8 already in NFC,
    // nothing after the top-level item. Decoded kinds: ulong, string, byte[],
    // List<object>, Dictionary<string, object>. The TypeScript twin is
    // decodeBdoCbor / decodeCanonicalBdoCbor in the PWA's _shared/bdoCbor.ts.

    private const int MaxDecodeBytes = 1024 * 1024;
    private const int MaxDecodeDepth = 32;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Strict structural decode. Prefer <see cref="DecodeCanonical"/> for untrusted bytes.</summary>
    public static object Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0) throw new BdoCborDecodeException("empty input", 0);
        if (bytes.Length > MaxDecodeBytes) throw new BdoCborDecodeException($"input larger than {MaxDecodeBytes} bytes", 0);
        var pos = 0;
        var value = ReadItem(bytes, ref pos, 0);
        if (pos != bytes.Length) throw new BdoCborDecodeException("trailing bytes", pos);
        return value;
    }

    /// <summary>
    /// Decode and prove canonicity: re-encoding must reproduce the input byte
    /// for byte. This is the gate for the canonical era.
    /// </summary>
    public static object DecodeCanonical(ReadOnlySpan<byte> bytes)
    {
        var value = Decode(bytes);
        if (CompareBytes(Encode(value), bytes) != 0)
            throw new BdoCborDecodeException("re-encoding does not reproduce the input", 0);
        return value;
    }

    private static void Need(ReadOnlySpan<byte> bytes, int pos, ulong n)
    {
        if ((ulong)pos + n > (ulong)bytes.Length) throw new BdoCborDecodeException("truncated", pos);
    }

    private static (int Major, ulong N) ReadHead(ReadOnlySpan<byte> bytes, ref int pos)
    {
        Need(bytes, pos, 1);
        var start = pos;
        var ib = bytes[pos++];
        var major = ib >> 5;
        var ai = ib & 0x1f;
        ulong n;
        switch (ai)
        {
            case < 24:
                n = (ulong)ai;
                break;
            case 24:
                Need(bytes, pos, 1);
                n = bytes[pos++];
                if (n < 24) throw new BdoCborDecodeException("non-minimal head", start);
                break;
            case 25:
                Need(bytes, pos, 2);
                n = ((ulong)bytes[pos] << 8) | bytes[pos + 1];
                pos += 2;
                if (n < 0x100) throw new BdoCborDecodeException("non-minimal head", start);
                break;
            case 26:
                Need(bytes, pos, 4);
                n = ((ulong)bytes[pos] << 24) | ((ulong)bytes[pos + 1] << 16) | ((ulong)bytes[pos + 2] << 8) | bytes[pos + 3];
                pos += 4;
                if (n < 0x10000) throw new BdoCborDecodeException("non-minimal head", start);
                break;
            default:
                // 27 = 64-bit (outside the subset Encode emits), 28-30 reserved, 31 indefinite.
                throw new BdoCborDecodeException($"unsupported additional info {ai}", start);
        }
        return (major, n);
    }

    private static object ReadItem(ReadOnlySpan<byte> bytes, ref int pos, int depth)
    {
        if (depth > MaxDecodeDepth) throw new BdoCborDecodeException("nesting too deep", pos);
        var start = pos;
        var (major, n) = ReadHead(bytes, ref pos);
        switch (major)
        {
            case 0:
                return n;
            case 2:
            {
                Need(bytes, pos, n);
                var octets = bytes.Slice(pos, (int)n).ToArray();
                pos += (int)n;
                return octets;
            }
            case 3:
            {
                Need(bytes, pos, n);
                string s;
                try
                {
                    s = StrictUtf8.GetString(bytes.Slice(pos, (int)n));
                }
                catch (DecoderFallbackException)
                {
                    throw new BdoCborDecodeException("invalid UTF-8", pos);
                }
                if (!s.IsNormalized(NormalizationForm.FormC)) throw new BdoCborDecodeException("text not in NFC", pos);
                pos += (int)n;
                return s;
            }
            case 4:
            {
                var list = new List<object>();
                for (ulong i = 0; i < n; i++) list.Add(ReadItem(bytes, ref pos, depth + 1));
                return list;
            }
            case 5:
            {
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                var prevStart = -1;
                var prevEnd = -1;
                for (ulong i = 0; i < n; i++)
                {
                    var keyStart = pos;
                    if (ReadItem(bytes, ref pos, depth + 1) is not string key)
                        throw new BdoCborDecodeException("map key is not text", keyStart);
                    if (prevStart >= 0 &&
                        CompareBytes(bytes[prevStart..prevEnd], bytes[keyStart..pos]) >= 0)
                        throw new BdoCborDecodeException("map keys not in strictly ascending order", keyStart);
                    prevStart = keyStart;
                    prevEnd = pos;
                    map[key] = ReadItem(bytes, ref pos, depth + 1);
                }
                return map;
            }
            default:
                // 1 negative ints, 6 tags, 7 floats/simple values: outside the profiles.
                throw new BdoCborDecodeException($"major type {major} is outside the profiles", start);
        }
    }

    /// <summary>SHA-256 of the canonical bytes (lowercase hex) — the Meta Commitment.</summary>
    public static string MetaCommitmentHex(ReadOnlySpan<byte> encoded) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(encoded)).ToLowerInvariant();
}

/// <summary>A payload that is not canonical BDO CBOR. Not "almost canonical": not canonical.</summary>
public sealed class BdoCborDecodeException : FormatException
{
    public int Offset { get; }

    public BdoCborDecodeException(string message, int offset)
        : base($"bdoCbor decode @{offset}: {message}")
    {
        Offset = offset;
    }
}
