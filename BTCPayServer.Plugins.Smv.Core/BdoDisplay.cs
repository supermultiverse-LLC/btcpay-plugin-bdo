using System;
using System.Collections.Generic;
using System.Linq;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// What the plugin shows for a canonical-era object read from the NODE ALONE
/// (CBOR epic Phase 2, RFC-PLUGIN-016; the sovereign-render half of evidence 1).
/// Built only from the meta payload's own bytes: no platform, no storage.
/// </summary>
public sealed record BdoDisplay(
    string Type,
    string? Name,
    string? Issuer,
    string? Description,
    string? ImageUrl,
    string? ExternalUrl,
    IReadOnlyList<(string Trait, string Value)> Attributes,
    string MetaCommitment,
    IReadOnlyList<BdoDisplayAttestation> Attestations)
{
    /// <summary>
    /// Public HTTP gateway used to DISPLAY ipfs:// media. Any gateway serves the
    /// same content-addressed bytes; this one is independent of Supermultiverse
    /// on purpose — rendering from the node must not need our infrastructure.
    /// </summary>
    public const string IpfsGateway = "https://ipfs.io/ipfs/";

    /// <summary>
    /// Null unless <paramref name="c"/> is a canonical object. <paramref name="genesisHeight"/>
    /// (S, the asset's genesis block) decides the platform key's cohort once key
    /// governance exists (ADR-031); before that it does not change the result.
    /// </summary>
    public static BdoDisplay? From(MetaClassification c, long? genesisHeight = null, PlatformGovernance? governance = null)
    {
        if (!c.IsCanonical || c.Representation is null || c.Encoded is null || c.MetaCommitment is null) return null;
        var rep = c.Representation;
        var md = rep.GetValueOrDefault("metadata") as Dictionary<string, object>;
        var content = rep.GetValueOrDefault("content") as Dictionary<string, object>;

        // A collectible's media IS the object; metadata.image is a preview pointer.
        var mediaUri = (content?.GetValueOrDefault("media") as List<object>)?
            .OfType<Dictionary<string, object>>().Select(m => m.GetValueOrDefault("uri") as string).FirstOrDefault(u => u is not null);
        var image = ToDisplayUrl(mediaUri ?? md?.GetValueOrDefault("image") as string);

        var attrs = (md?.GetValueOrDefault("attributes") as List<object>)?
            .OfType<Dictionary<string, object>>()
            .Select(a => (Trait: a.GetValueOrDefault("trait") as string, Value: a.GetValueOrDefault("value") as string))
            .Where(a => a.Trait is not null && a.Value is not null)
            .Select(a => (a.Trait!, a.Value!))
            .ToList() ?? new List<(string, string)>();

        var target = BdoObject.AttestationTargetOf(rep);
        var attestations = BdoObject.EmbeddedAttestations(rep).Select(e =>
        {
            if (e.Attestation is null) return new BdoDisplayAttestation("unknown", null, false, e.Error);
            var ok = BdoNostr.VerifyEmbedded(e.Attestation, target, out var err);
            if (e.Attestation.Role != "platform")
                return new BdoDisplayAttestation(e.Attestation.Role, e.Attestation.Signer, ok, ok ? null : err);
            var g = PlatformKeys.Status(e.Attestation.Signer, genesisHeight, governance);
            return new BdoDisplayAttestation(e.Attestation.Role, e.Attestation.Signer, ok, ok ? null : err,
                PlatformKeyId: g.KeyId, PlatformStatus: g.Status,
                PlatformLabel: PlatformKeys.IsOurs(g.Status) ? g.Label : null);
        }).ToList();

        return new BdoDisplay(
            Type: rep.GetValueOrDefault("type") as string ?? "unknown",
            Name: md?.GetValueOrDefault("name") as string,
            Issuer: md?.GetValueOrDefault("issuer") as string,
            Description: md?.GetValueOrDefault("description") as string,
            ImageUrl: image,
            ExternalUrl: HttpOnly(md?.GetValueOrDefault("external_url") as string),
            Attributes: attrs,
            MetaCommitment: c.MetaCommitment,
            Attestations: attestations);
    }

    /// <summary>ipfs://CID[/path] → public gateway; http(s) kept; anything else dropped.</summary>
    public static string? ToDisplayUrl(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        if (uri.StartsWith("ipfs://", StringComparison.Ordinal))
        {
            var rest = uri["ipfs://".Length..];
            return rest.Length > 0 && rest.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '/' or '.' or '-' or '_')
                ? IpfsGateway + rest
                : null;
        }
        return HttpOnly(uri);
    }

    private static string? HttpOnly(string? url)
        => !string.IsNullOrWhiteSpace(url)
           && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)
           && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri : null;
}

/// <summary>
/// One embedded signature as verified from the object's own bytes. For platform
/// signatures, <see cref="PlatformStatus"/> is the key's cohort (ADR-031) and
/// <see cref="PlatformLabel"/> is set only when that cohort counts as ours.
/// </summary>
public sealed record BdoDisplayAttestation(
    string Role,
    string? Signer,
    bool Valid,
    string? Reason,
    string? PlatformKeyId = null,
    string? PlatformStatus = null,
    string? PlatformLabel = null);
