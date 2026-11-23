# Bitcoin Digital Objects for BTCPay Server

**Issue, verify, deliver and manage Bitcoin Digital Objects (BDOs) — unique,
Bitcoin-anchored digital objects — right from your BTCPay Server.**

Certificates of authenticity, tickets, warranties, limited editions,
memberships: mint them as verifiable objects anchored on Bitcoin mainnet, and
hand them to customers with a link on **your own domain** — no wallet needed
on their side.

📖 **[User Guide](./docs/USER-GUIDE.md)** — the complete merchant
documentation, from install to delivering your first BDO.

---

## What you get

| | |
|---|---|
| **Create** | Mint single BDOs or numbered series (N unique objects anchored in ONE Bitcoin transaction). Upload the image from your device; costs shown on the button before you pay. |
| **Pay with credits** | An internal credit balance pays mint fees instantly — no invoice round-trip. Lightning fallback when the balance is short. Plans (Silver/Gold/Diamond) and top-ups are purchased in-plugin with any Lightning wallet, activated instantly. |
| **Deliver** | One-click **claim links on your own BTCPay domain**: the customer opens the link, enters their email, types a one-time code — and the BDO is theirs. Accounts auto-provisioned; no password, no wallet, no third-party branding. |
| **Verify** | Public verification for every BDO: signed metadata, downloadable cryptographic proof, Bitcoin anchor (mempool link), IPFS-pinned image. Anyone can audit without trusting you or the platform. |
| **Custody your way** | Hosted mode (zero infrastructure, custodial with a guaranteed self-custody exit path) or **BYON** — bring your own `tapd` node and hold the keys, with platform registration signed by *your own* Nostr key (Gold+, or after your first Hosted mint). |
| **Onboard in one field** | The Store's BDO account activates with an email + 6-digit code, without leaving BTCPay. |

Requirements: **BTCPay Server ≥ 2.4.0** (built against 2.4.0, checked up to
2.4.7). Hosted mode needs nothing else;
self-custody mode needs your own Taproot Assets (`tapd`) node.

---

## Install

1. In BTCPay, open **Server Settings → Plugins**, find **Bitcoin Digital
   Objects** in the plugin directory and press **Install**.
2. Restart BTCPay when it asks.
3. Open **Bitcoin Digital Objects** in your Store's sidebar and follow the
   [User Guide](./docs/USER-GUIDE.md).

---

## Trust model

- Every BDO's issuance is committed inside a **real Bitcoin mainnet
  transaction** (Taproot Assets protocol) — no sidechain, no bridge.
- Metadata is canonicalized, hashed and **signed** — by the platform, or by
  the merchant's **own key** (Gold+/BYON) for platform-independent authorship.
- Proofs are downloadable and independently verifiable; images are pinned to
  IPFS (content-addressed).
- Hosted custody is explicit about being custodial, and **Send is the exit
  path**: any BDO can be withdrawn to self-custody at any time.
- The STAS-01 trust model does not require trusting Supermultiverse or any
  issuer — verification runs against Bitcoin.

**Read the full vision:** [MANIFESTO.md](./MANIFESTO.md)

---

## For developers

- Plugin source: `BTCPayServer.Plugins.Smv/` (.NET 10, targets the BTCPay
  plugin system; the BTCPay host assemblies it links against are pinned under
  `lib/btcpay/`).
- Build from source (needs the .NET 10 SDK):

```bash
git clone https://github.com/supermultiverse-LLC/btcpay-plugin-bdo.git
cd btcpay-plugin-bdo
dotnet build BTCPayServer.Plugins.Smv/BTCPayServer.Plugins.Smv.csproj -c Release
```

---

## Links

- [User Guide](./docs/USER-GUIDE.md)
- [STAS-01 standard](https://github.com/supermultiverse-LLC/stas-standard)
- [Bitcoin Digital Objects](https://github.com/supermultiverse-LLC/bitcoin-digital-objects)
- [Supermultiverse](https://supermultiverse.io) · [Terms](https://app.supermultiverse.io/legal)

Built and maintained by [Supermultiverse](https://supermultiverse.io).
