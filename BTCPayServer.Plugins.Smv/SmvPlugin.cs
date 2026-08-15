using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Abstractions.Services;
using BTCPayServer.Plugins.Smv.Backends;
using BTCPayServer.Plugins.Smv.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BTCPayServer.Plugins.Smv;

public class SmvPlugin : BaseBTCPayServerPlugin
{
    /// <summary>
    /// 2.4.0, not 2.2.0.
    /// </summary>
    /// <remarks>
    /// The old floor was inherited, never chosen. We build against
    /// lib/btcpay 2.4.0, we test against 2.4.x, and nobody has ever run this
    /// on 2.2.0 — so the manifest was promising a compatibility we had no
    /// evidence for. A merchant on 2.2.0 who installed it and hit a missing
    /// API would have seen the failure appear in BTCPay's public plugin
    /// directory with our name on it.
    ///
    /// Raising the floor is not a restriction; it is declining to promise
    /// something we do not support. Lower it again the day someone actually
    /// builds and certifies against an older BTCPay.
    /// </remarks>
    public override IBTCPayServerPlugin.PluginDependency[] Dependencies { get; } =
    {
        new() { Identifier = nameof(BTCPayServer), Condition = ">=2.4.0" }
    };

    public override void Execute(IServiceCollection services)
    {
        // P2 (C2): single entry inside the Store's Integrations menu (no server
        // header entry). Sub-navigation lives in _SmvPluginNav.cshtml.
        services.AddUIExtension("store-integrations-nav", "SmvNavExtension");

        // P2 (C4): server-admin entry for the one-shot migration surface.
        services.AddUIExtension("server-nav", "SmvServerNavExtension");

        services.AddMemoryCache();

        services.AddSingleton<ISettingsRepositoryAccessor, SmvSettingsAccessor>();

        // P2 (C1, inert): Store-scoped settings plumbing. New services only — no
        // consumer wiring yet, so plugin behaviour is unchanged.
        // Protector is stateless and holds a single DataProtection key ring: Singleton.
        // Provider depends on the request-scoped IStoreRepository: Scoped.
        services.AddSingleton<ISmvCredentialProtector, SmvCredentialProtector>();
        services.AddScoped<ISmvStoreSettingsProvider, SmvStoreSettingsProvider>();

        // P2 (C4): one-shot migration component. Scoped: depends on the Scoped
        // Store settings provider (IStoreRepository).
        services.AddScoped<SmvMigration>();

        // OAuth Connect (RFC-PLUGIN-007): keeps the per-Store mwv1_ fresh; consumed by
        // the resolver before it hands a token to a backend.
        services.AddScoped<Services.OAuth.SmvOAuthTokenService>();
        services.AddHttpClient("smv-oauth");

        // BYON registration (RFC-PLUGIN-006 P2-2c): pin + envelope + register-external-asset.
        services.AddScoped<Services.ByonRegistrationService>();

        // Asset ownership backend seam (P1): controllers depend on IAssetBackend
        // via the resolver instead of instantiating TapdClient directly.
        services.AddScoped<IAssetBackendResolver, SmvSettingsAssetBackendResolver>();

        services.AddHttpClient<SmvPublicApiClient>(c =>
        {
            c.DefaultRequestHeaders.UserAgent.ParseAdd("BTCPayServer.Plugins.Smv/0.1");
        });

        services.AddHttpClient("smv-decode");
        services.AddHttpClient("smv-public");

        services.AddSingleton<SmvCache>();
        services.AddSingleton<ISmvAssetProofLoader, SmvPublicApiProofLoader>();
        services.AddSingleton<StasProofDecoder>();
    }
}
