using System;
using System.Collections.Generic;
using System.Linq;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// Supermultiverse platform attestation keys and their governance (decision A2;
/// ADR-031 in bdo-evidence; docs/alignment/MAPA-COMUN.md §4).
///
/// A canonical BDO carries its platform attestation inside the genesis meta of
/// its Taproot Asset, so the objective time of that signature is the block
/// height of the asset's genesis transaction (S). Keys are judged by cohort:
///
///   legacy key      S &lt; A_p → legacy_pre_governance     S ≥ A_p → unauthorized
///   authorized key  S &lt; A_p → unauthorized              S ≥ A_p → authorized,
///                   unless a Root-signed transition cut it off at S ≥ cutoff → unauthorized
///
/// Mirrors <c>cohort_status</c> in bdo-evidence/tools/ceremony/prepare-platform-authorization.py
/// and <c>platformKeyStatus</c> in the platform's supabase/functions/_shared/platformKeys.ts.
/// Before the ceremony there is no governance yet (CutoverHeight null): every
/// object of the legacy key is pre-governance.
/// </summary>
public static class PlatformKeys
{
    public const string LegacyPreGovernance = "legacy_pre_governance";
    public const string Authorized = "authorized";
    public const string Unauthorized = "unauthorized";
    /// <summary>Governance exists but the genesis height is unknown: never assume.</summary>
    public const string Undetermined = "undetermined";
    /// <summary>Not a key of this deployment.</summary>
    public const string UnknownKey = "unknown_key";

    public static readonly PlatformGovernance Current = new(
        CutoverHeight: null,
        Keys: new[]
        {
            new PlatformKey(
                KeyId: "smv-platform-attestation-01",
                PublicKeyXonlyHex: "e6ff4bc9fae799f5eeb5cdf2821146c0962a084c03139eb3cd4c7285a5284b79",
                Label: "Supermultiverse",
                IsLegacy: true),
        });

    public static PlatformKeyVerdict Status(string signerXonlyHex, long? genesisHeight, PlatformGovernance? governance = null)
    {
        var gov = governance ?? Current;
        long? s = genesisHeight is > 0 ? genesisHeight : null;
        var key = gov.Keys.FirstOrDefault(k =>
            string.Equals(k.PublicKeyXonlyHex, signerXonlyHex, StringComparison.OrdinalIgnoreCase));
        if (key is null) return new PlatformKeyVerdict(null, null, UnknownKey, s, gov.CutoverHeight);

        string status;
        if (gov.CutoverHeight is null)
            status = key.IsLegacy ? LegacyPreGovernance : Unauthorized;
        else if (s is null)
            status = Undetermined;
        else if (key.IsLegacy)
            status = s < gov.CutoverHeight ? LegacyPreGovernance : Unauthorized;
        else if (s < gov.CutoverHeight)
            status = Unauthorized;
        else if (key.TransitionCutoffHeight is > 0 && s >= key.TransitionCutoffHeight)
            status = Unauthorized;
        else
            status = Authorized;

        return new PlatformKeyVerdict(key.KeyId, key.Label, status, s, gov.CutoverHeight);
    }

    /// <summary>Statuses under which a platform signature may be shown as ours.</summary>
    public static bool IsOurs(string status) => status is Authorized or LegacyPreGovernance;
}

public sealed record PlatformKey(
    string KeyId,
    string PublicKeyXonlyHex,
    string Label,
    bool IsLegacy,
    string? AuthorizationRecordId = null,
    long? TransitionCutoffHeight = null);

public sealed record PlatformGovernance(long? CutoverHeight, IReadOnlyList<PlatformKey> Keys);

public sealed record PlatformKeyVerdict(string? KeyId, string? Label, string Status, long? GenesisHeight, long? CutoverHeight);
