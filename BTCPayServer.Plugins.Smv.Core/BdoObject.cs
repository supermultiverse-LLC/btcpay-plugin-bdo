using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// The canonical BDO object on top of <see cref="BdoCbor"/> (CBOR epic Phase 2,
/// RFC-PLUGIN-016). C# twin of the PWA's <c>_shared/bdoObject.ts</c>; both are
/// held to the same expected bytes (BdoObjectTests / scripts/test-bdo-object.ts).
///
///   ClassifyMeta      — which era an on-chain meta payload belongs to (D4).
///   Build             — mint fields → Representation through a CLOSED
///                       allow-list (D3): the Form is public and permanent.
///   AttestationTarget — bdo-attestation 0.2.0: SHA-256 of the Form with every
///                       bdo-attestation item removed (any ver), slot omitted
///                       when empty.
///
/// Profiles pinned: bdo-representation 0.2.0, bdo-serialization-cbor 0.2.0,
/// bdo-encoding-cbor 0.1.0, bdo-taproot-binding 0.2.0, bdo-attestation 0.2.0.
/// </summary>
public static class BdoObject
{
    public static readonly IReadOnlyList<string> Types =
        new[] { "collectible", "ticket", "membership", "redeemable", "certificate" };

    /// <summary>Types this deployment PRODUCES in the canonical era (Phase 2).</summary>
    public static readonly IReadOnlyList<string> CanonicalMintTypes = new[] { "collectible", "certificate" };

    /// <summary>Era name shared with the platform (asset_metadata.bdo_era).</summary>
    public const string EraCanonical = "stas-bdo-cbor";

    public const string IdentityScheme = "taproot-assets-genesis";
    public const string IntegrityScheme = "carrier-commitment";
    public const string AttestationNs = "urn:stas:ext";
    public const string AttestationId = "bdo-attestation";
    public const string AttestationVer = "0.2.0";
    public const string AttestationPurpose = "bdo_asset_signature";
    public const string AttestationDomain = "supermultiverse.io";

    /// <summary>Pre-adoption literals: recognised on LEGACY-era objects only, never emitted.</summary>
    public const string LegacyAttestationPurpose = "supermultiverse_asset_signature";
    public const string LegacyAttestationDomain = "supermultiverse";

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex Hex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex HexPairs = new("^(?:[0-9a-fA-F]{2})+$", RegexOptions.CultureInvariant);

    // ── Era detection (D4) ──────────────────────────────────────────────────

    /// <summary>
    /// Classify raw on-chain meta bytes (meta_reveal data, hex-decoded once).
    /// canonical: map header (0xA0–0xBF) + strict decode + byte-exact re-encode
    /// + a text <c>type</c> (unknown Types stay canonical, inert). legacy-json:
    /// JSON object text, also the pre-2026-07-26 relay double-hex form.
    /// opaque: anything else — present name/type/amount honestly.
    /// </summary>
    public static MetaClassification ClassifyMeta(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return MetaClassification.Opaque("empty meta");

        if (bytes[0] >= 0xa0 && bytes[0] <= 0xbf)
        {
            object decoded;
            try
            {
                decoded = BdoCbor.DecodeCanonical(bytes);
            }
            catch (BdoCborDecodeException ex)
            {
                return MetaClassification.Opaque("not canonical CBOR: " + ex.Message);
            }
            if (decoded is not Dictionary<string, object> rep || rep.GetValueOrDefault("type") is not string)
                return MetaClassification.Opaque("CBOR map without a text `type`");
            return MetaClassification.Canonical(bytes, rep, BdoCbor.MetaCommitmentHex(bytes));
        }

        var direct = LegacyJson(bytes);
        if (direct is not null) return MetaClassification.LegacyJson(direct, doubleHex: false);

        var asText = TryUtf8(bytes);
        if (asText is not null && HexPairs.IsMatch(asText))
        {
            var inner = LegacyJson(Convert.FromHexString(asText));
            if (inner is not null) return MetaClassification.LegacyJson(inner, doubleHex: true);
        }
        return MetaClassification.Opaque("neither canonical CBOR nor legacy JSON");
    }

    private static string? TryUtf8(byte[] bytes)
    {
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return null; }
    }

    private static string? LegacyJson(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes[0] != (byte)'{') return null;
        var text = TryUtf8(bytes);
        if (text is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? text : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ── Representation checks ───────────────────────────────────────────────

    /// <summary>Profile-level problems of a decoded Representation (empty = conforming). Reported, never "fixed".</summary>
    public static List<string> RepresentationIssues(IReadOnlyDictionary<string, object> rep)
    {
        var issues = new List<string>();
        var type = rep.GetValueOrDefault("type") as string;
        if (type is null || !Types.Contains(type)) issues.Add($"unknown type '{type}' (inert: display only)");
        if (rep.GetValueOrDefault("identity") is not Dictionary<string, object> id || id.GetValueOrDefault("scheme") as string != IdentityScheme)
            issues.Add($"identity.scheme must be '{IdentityScheme}'");
        if (rep.GetValueOrDefault("integrity") is not Dictionary<string, object> ig || ig.GetValueOrDefault("scheme") as string != IntegrityScheme)
            issues.Add($"integrity.scheme must be '{IntegrityScheme}'");
        if (rep.ContainsKey("capabilities")) issues.Add("capabilities is RESERVED and must be omitted");
        if (rep.ContainsKey("metadata") &&
            (rep["metadata"] is not Dictionary<string, object> md || md.GetValueOrDefault("name") is not string))
            issues.Add("metadata.name is required when metadata is present");

        var c = rep.GetValueOrDefault("content") as Dictionary<string, object>;
        switch (type)
        {
            case "collectible":
                if (c?.GetValueOrDefault("media") is not List<object> { Count: > 0 })
                    issues.Add("collectible requires content.media with at least one entry");
                break;
            case "certificate":
                if (c?.GetValueOrDefault("subject") is not string || c.GetValueOrDefault("declaration") is not string)
                    issues.Add("certificate requires content.subject and content.declaration");
                break;
            case "ticket":
                if (c?.GetValueOrDefault("event") is not string) issues.Add("ticket requires content.event");
                break;
            case "membership":
                if (c?.GetValueOrDefault("grant") is not string) issues.Add("membership requires content.grant");
                break;
            case "redeemable":
                if (c?.GetValueOrDefault("promise") is not string || c.GetValueOrDefault("redemptions") is not ulong)
                    issues.Add("redeemable requires content.promise and content.redemptions");
                break;
        }
        return issues;
    }

    // ── Mapper with the closed allow-list (D3, D5) ──────────────────────────

    private const int MaxText = 2000;
    private const int MaxAttributes = 64;

    private static string? Text(string? v, string field, int max = MaxText)
    {
        if (v is null) return null;
        var t = v.Trim();
        if (t.Length == 0) return null; // absent, never empty
        if (t.Length > max) throw new ArgumentException($"{field} longer than {max} characters");
        return t;
    }

    private static string? HttpUrl(string? v, string field)
    {
        var t = Text(v, field);
        if (t is null) return null;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http"))
            throw new ArgumentException($"{field} must be an absolute http(s) URI");
        return t;
    }

    private static string MediaUri(string? v, string field)
    {
        var t = Text(v, field) ?? throw new ArgumentException($"{field} is required");
        // D2: permanent locations. ipfs:// is the norm; https for sources we do not host.
        if (!t.StartsWith("ipfs://", StringComparison.Ordinal) && !t.StartsWith("https://", StringComparison.Ordinal))
            throw new ArgumentException($"{field} must be ipfs:// or https://");
        return t;
    }

    private static Dictionary<string, object?>? Sha256Ref(string? hex, string subject)
    {
        if (hex is null) return null;
        if (!Hex64.IsMatch(hex)) throw new ArgumentException($"sha256 for {subject} must be 64 lowercase hex");
        return new() { ["subject"] = subject, ["alg"] = "sha-256", ["digest"] = Convert.FromHexString(hex) };
    }

    /// <summary>
    /// Representation from mint fields. ONLY the fields named here reach the
    /// Form. No attestations here — see <see cref="WithAttestations"/>.
    /// </summary>
    public static Dictionary<string, object> Build(BdoMintFields f)
    {
        if (!CanonicalMintTypes.Contains(f.Type))
            throw new ArgumentException($"type '{f.Type}' is not produced in the canonical era yet");
        var name = Text(f.Name, "name", 200) ?? throw new ArgumentException("name is required");

        var attributes = (f.Attributes ?? Array.Empty<BdoAttribute>())
            .Select((a, i) => (Trait: Text(a.Trait, $"attributes[{i}].trait", 200), Value: Text(a.Value, $"attributes[{i}].value", 500)))
            .Where(a => a.Trait is not null && a.Value is not null)
            .Select(a => (object)new Dictionary<string, object?> { ["trait"] = a.Trait, ["value"] = a.Value })
            .ToList();
        if (attributes.Count > MaxAttributes) throw new ArgumentException($"more than {MaxAttributes} attributes");

        var refs = new List<object>();
        Dictionary<string, object?> content;
        string? image = null;

        if (f.Type == "collectible")
        {
            var media = f.Media ?? throw new ArgumentException("collectible requires media");
            content = new()
            {
                ["media"] = new List<object>
                {
                    new Dictionary<string, object?>
                    {
                        ["uri"] = MediaUri(media.Uri, "media.uri"),
                        ["content_type"] = Text(media.ContentType, "media.contentType", 100),
                    },
                },
            };
            if (Sha256Ref(media.Sha256Hex, "content.media.0") is { } r) refs.Add(r);
        }
        else
        {
            var subject = Text(f.Certificate?.Subject, "certificate.subject", 500);
            var declaration = Text(f.Certificate?.Declaration, "certificate.declaration");
            if (subject is null || declaration is null)
                throw new ArgumentException("certificate requires subject and declaration");
            content = new()
            {
                ["subject"] = subject,
                ["declaration"] = declaration,
                ["reference"] = Text(f.Certificate?.Reference, "certificate.reference", 200),
            };
            if (f.Media is { } m)
            {
                image = MediaUri(m.Uri, "media.uri");
                if (Sha256Ref(m.Sha256Hex, "metadata.image") is { } r) refs.Add(r);
            }
        }

        var rep = new Dictionary<string, object?>
        {
            ["type"] = f.Type,
            ["identity"] = new Dictionary<string, object?> { ["scheme"] = IdentityScheme },
            ["integrity"] = new Dictionary<string, object?>
            {
                ["scheme"] = IntegrityScheme,
                ["refs"] = refs.Count > 0 ? refs : null,
            },
            ["content"] = content,
            ["metadata"] = new Dictionary<string, object?>
            {
                ["name"] = name,
                ["issuer"] = Text(f.Issuer, "issuer", 200),
                ["description"] = Text(f.Description, "description"),
                ["image"] = image,
                ["collection"] = Text(f.Collection, "collection", 200),
                ["external_url"] = HttpUrl(f.ExternalUrl, "externalUrl"),
                ["attributes"] = attributes.Count > 0 ? attributes : null,
            },
        };
        // Round-trip so the result is exactly what will be committed.
        return (Dictionary<string, object>)BdoCbor.DecodeCanonical(BdoCbor.Encode(rep));
    }

    // ── Attestations (bdo-attestation 0.2.0) ────────────────────────────────

    private static bool IsAttestationItem(object item) =>
        item is Dictionary<string, object> m &&
        m.GetValueOrDefault("ns") as string == AttestationNs &&
        m.GetValueOrDefault("id") as string == AttestationId; // any `ver`

    /// <summary>The Representation with every bdo-attestation item removed (slot omitted if empty).</summary>
    public static Dictionary<string, object> StripAttestations(IReadOnlyDictionary<string, object> rep)
    {
        var output = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (k, v) in rep)
        {
            if (k != "extensions") output[k] = v;
        }
        if (rep.GetValueOrDefault("extensions") is List<object> items)
        {
            var kept = items.Where(i => !IsAttestationItem(i)).ToList();
            if (kept.Count > 0) output["extensions"] = kept;
        }
        else if (rep.TryGetValue("extensions", out var malformed))
        {
            output["extensions"] = malformed; // preserved, reported elsewhere
        }
        return output;
    }

    /// <summary>SHA-256 (lowercase hex) of the Attestation Target Form of a Representation.</summary>
    public static string AttestationTargetOf(IReadOnlyDictionary<string, object> rep) =>
        BdoCbor.MetaCommitmentHex(BdoCbor.Encode(StripAttestations(rep)));

    /// <summary>Attestation Target Digest RECOMPUTED from an Encoded Form (decode → strip → re-encode → hash).</summary>
    public static string AttestationTarget(byte[] encoded)
    {
        if (BdoCbor.DecodeCanonical(encoded) is not Dictionary<string, object> rep)
            throw new BdoCborDecodeException("Encoded Form is not a map", 0);
        return AttestationTargetOf(rep);
    }

    /// <summary>Payload octets of an embedded attestation item (our S0-bis proposal: deterministic CBOR).</summary>
    public static byte[] EncodeAttestationPayload(BdoAttestation a)
    {
        if (!Hex64.IsMatch(a.Target)) throw new ArgumentException("attestation target must be 64 lowercase hex");
        return BdoCbor.Encode(new Dictionary<string, object?>
        {
            ["role"] = a.Role,
            ["scheme"] = a.Scheme,
            ["signer"] = a.Signer,
            ["target"] = a.Target,
            ["signature"] = a.Signature,
            ["evidence"] = a.Evidence,
        });
    }

    public static BdoAttestation DecodeAttestationPayload(byte[] payload)
    {
        if (BdoCbor.DecodeCanonical(payload) is not Dictionary<string, object> m)
            throw new BdoCborDecodeException("attestation payload is not a map", 0);
        string Req(string k) => m.GetValueOrDefault(k) as string
            ?? throw new BdoCborDecodeException($"attestation payload lacks text '{k}'", 0);
        var evidence = m.GetValueOrDefault("evidence");
        if (evidence is not null and not byte[])
            throw new BdoCborDecodeException("attestation evidence must be octets", 0);
        return new BdoAttestation(Req("role"), Req("scheme"), Req("signer"), Req("target"), Req("signature"), evidence as byte[]);
    }

    /// <summary>The Representation with the given attestations embedded (after existing non-attestation items).</summary>
    public static Dictionary<string, object> WithAttestations(IReadOnlyDictionary<string, object> rep, IEnumerable<BdoAttestation> attestations)
    {
        var output = StripAttestations(rep);
        var items = output.GetValueOrDefault("extensions") is List<object> existing ? new List<object>(existing) : new List<object>();
        foreach (var a in attestations)
        {
            items.Add(new Dictionary<string, object>
            {
                ["id"] = AttestationId,
                ["ns"] = AttestationNs,
                ["ver"] = AttestationVer,
                ["req"] = "MAY_IGNORE",
                ["payload"] = EncodeAttestationPayload(a),
            });
        }
        if (items.Count > 0) output["extensions"] = items;
        return output;
    }

    /// <summary>Embedded attestations; undecodable items are reported, not thrown.</summary>
    public static List<EmbeddedAttestation> EmbeddedAttestations(IReadOnlyDictionary<string, object> rep)
    {
        var found = new List<EmbeddedAttestation>();
        if (rep.GetValueOrDefault("extensions") is not List<object> items) return found;
        foreach (var item in items.Where(IsAttestationItem))
        {
            var m = (Dictionary<string, object>)item;
            var ver = m.GetValueOrDefault("ver") as string;
            if (m.GetValueOrDefault("payload") is not byte[] payload)
            {
                found.Add(new EmbeddedAttestation(null, "attestation item without octet payload", ver));
                continue;
            }
            try
            {
                found.Add(new EmbeddedAttestation(DecodeAttestationPayload(payload), null, ver));
            }
            catch (Exception ex) when (ex is BdoCborDecodeException or FormatException)
            {
                found.Add(new EmbeddedAttestation(null, ex.Message, ver));
            }
        }
        return found;
    }

    /// <summary>Final Encoded Form and its two digests, ready for Inline minting.</summary>
    public static EncodedBdoObject Encode(IReadOnlyDictionary<string, object> rep)
    {
        var encoded = BdoCbor.Encode(rep);
        return new EncodedBdoObject(encoded, BdoCbor.MetaCommitmentHex(encoded), AttestationTargetOf(rep));
    }
}

public sealed record BdoAttribute(string? Trait, string? Value);

public sealed record BdoMediaInput(string Uri, string? ContentType = null, string? Sha256Hex = null);

/// <summary>certificate content. <c>Subject</c> names the certified ACHIEVEMENT or item, never a person.</summary>
public sealed record BdoCertificateInput(string Subject, string Declaration, string? Reference = null);

public sealed record BdoMintFields(
    string Type,
    string Name,
    string? Issuer = null,
    string? Description = null,
    string? Collection = null,
    string? ExternalUrl = null,
    IReadOnlyList<BdoAttribute>? Attributes = null,
    BdoMediaInput? Media = null,
    BdoCertificateInput? Certificate = null);

/// <summary>role: creator | platform | witness; scheme: nostr-event | bip322-message | secp256k1-digest.</summary>
public sealed record BdoAttestation(
    string Role,
    string Scheme,
    string Signer,
    string Target,
    string Signature,
    byte[]? Evidence = null);

public sealed record EmbeddedAttestation(BdoAttestation? Attestation, string? Error, string? Ver);

public sealed record EncodedBdoObject(byte[] Encoded, string MetaCommitment, string AttestationTarget);

public sealed class MetaClassification
{
    public string Era { get; private init; } = "opaque";
    public byte[]? Encoded { get; private init; }
    public Dictionary<string, object>? Representation { get; private init; }
    public string? MetaCommitment { get; private init; }
    public string? JsonText { get; private init; }
    public bool DoubleHex { get; private init; }
    public string? Reason { get; private init; }

    public bool IsCanonical => Era == "canonical";
    public bool IsLegacyJson => Era == "legacy-json";

    internal static MetaClassification Canonical(byte[] encoded, Dictionary<string, object> rep, string commitment) =>
        new() { Era = "canonical", Encoded = encoded, Representation = rep, MetaCommitment = commitment };

    internal static MetaClassification LegacyJson(string text, bool doubleHex) =>
        new() { Era = "legacy-json", JsonText = text, DoubleHex = doubleHex };

    internal static MetaClassification Opaque(string reason) => new() { Era = "opaque", Reason = reason };
}
