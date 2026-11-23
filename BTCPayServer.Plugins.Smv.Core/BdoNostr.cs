using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// `nostr-event` attestations (urn:stas:ext:bdo-attestation 0.2.0) — the C#
/// twin of the PWA's <c>_shared/bdoAttest.ts</c> verification. CBOR epic
/// Phase 2, RFC-PLUGIN-016.
///
/// A creator signs, with a NIP-07 extension, a kind-30078 event whose tags
/// carry exactly one each of purpose (<c>bdo_asset_signature</c>), domain
/// (<c>supermultiverse.io</c>) and metadata_hash (= the Attestation Target
/// Digest; the tag name is historical). Before such an event is embedded in
/// an object forever it is verified here: event id recomputed per NIP-01 and
/// the BIP-340 signature checked (<see cref="Bip340"/>).
/// </summary>
public static class BdoNostr
{
    public const int AttestationKind = 30078;

    private static readonly Regex Hex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex128 = new("^[0-9a-f]{128}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Validate a signed event (JSON exactly as the signer returned it) against
    /// the expected target. On success the attestation's evidence is the UTF-8
    /// of <paramref name="eventJson"/>, byte-preserved.
    /// </summary>
    public static bool TryValidate(
        string eventJson,
        string expectedTarget,
        string role,
        out BdoAttestation? attestation,
        out string? error)
    {
        attestation = null;
        error = null;
        if (string.IsNullOrWhiteSpace(eventJson)) { error = "no signed event"; return false; }

        string id, pubkey, sig, content;
        long createdAt;
        int kind;
        List<string[]> tags;
        try
        {
            using var doc = JsonDocument.Parse(eventJson);
            var r = doc.RootElement;
            id = r.GetProperty("id").GetString() ?? "";
            pubkey = r.GetProperty("pubkey").GetString() ?? "";
            sig = r.GetProperty("sig").GetString() ?? "";
            content = r.GetProperty("content").GetString() ?? "";
            createdAt = r.GetProperty("created_at").GetInt64();
            kind = r.GetProperty("kind").GetInt32();
            tags = r.GetProperty("tags").EnumerateArray()
                .Select(t => t.EnumerateArray().Select(x => x.GetString() ?? throw new FormatException()).ToArray())
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            error = "malformed event";
            return false;
        }

        if (kind != AttestationKind) { error = $"event kind {kind} is not {AttestationKind}"; return false; }
        if (!Hex64.IsMatch(pubkey) || !Hex64.IsMatch(id) || !Hex128.IsMatch(sig)) { error = "malformed event keys"; return false; }
        if (createdAt < 0) { error = "malformed created_at"; return false; }

        // Fail closed on anything our NIP-01 serializer below would not
        // reproduce exactly as a JavaScript signer did (printable ASCII only).
        if (!IsPrintableAscii(content) || tags.Any(t => t.Any(v => !IsPrintableAscii(v))))
        {
            error = "event carries characters outside printable ASCII";
            return false;
        }

        string? One(string name)
        {
            var hits = tags.Where(t => t.Length >= 2 && t[0] == name).ToList();
            return hits.Count == 1 ? hits[0][1] : null;
        }
        var purpose = One("purpose");
        var domain = One("domain");
        var hashTag = One("metadata_hash");
        if (purpose is null || domain is null || hashTag is null)
        {
            error = "tags purpose, domain and metadata_hash must each appear exactly once";
            return false;
        }
        if (purpose != BdoObject.AttestationPurpose) { error = $"purpose '{purpose}' is not {BdoObject.AttestationPurpose}"; return false; }
        if (domain != BdoObject.AttestationDomain) { error = $"domain '{domain}' is not {BdoObject.AttestationDomain}"; return false; }
        if (hashTag != expectedTarget) { error = "the signature covers a different digest — sign again"; return false; }

        var recomputed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SerializeForId(pubkey, createdAt, kind, tags, content)))).ToLowerInvariant();
        if (recomputed != id) { error = "event id does not match its content"; return false; }
        if (!Bip340.Verify(sig, id, pubkey)) { error = "BIP-340 signature does not verify"; return false; }

        attestation = new BdoAttestation(role, "nostr-event", pubkey, expectedTarget, sig, Encoding.UTF8.GetBytes(eventJson));
        return true;
    }

    /// <summary>Validate an EMBEDDED attestation against the object's recomputed target.</summary>
    public static bool VerifyEmbedded(BdoAttestation a, string recomputedTarget, out string? error)
    {
        error = null;
        if (a.Scheme != "nostr-event") { error = $"scheme {a.Scheme} is not validated here"; return false; }
        if (a.Target != recomputedTarget) { error = "target does not match the object"; return false; }
        if (a.Evidence is null) { error = "no signed event in the attestation"; return false; }
        string json;
        try { json = new UTF8Encoding(false, true).GetString(a.Evidence); }
        catch (DecoderFallbackException) { error = "evidence is not UTF-8"; return false; }
        if (!TryValidate(json, recomputedTarget, a.Role, out var v, out error)) return false;
        if (v!.Signer != a.Signer || v.Signature != a.Signature)
        {
            error = "attestation fields do not match the signed event";
            return false;
        }
        return true;
    }

    /// <summary>NIP-01: JSON of [0, pubkey, created_at, kind, tags, content], no whitespace.</summary>
    private static string SerializeForId(string pubkey, long createdAt, int kind, List<string[]> tags, string content)
    {
        var sb = new StringBuilder();
        sb.Append("[0,").Append(Q(pubkey)).Append(',').Append(createdAt).Append(',').Append(kind).Append(",[");
        for (var i = 0; i < tags.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('[').Append(string.Join(",", tags[i].Select(Q))).Append(']');
        }
        sb.Append("],").Append(Q(content)).Append(']');
        return sb.ToString();
    }

    private static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static bool IsPrintableAscii(string s) => s.All(c => c >= 0x20 && c < 0x7f);
}
