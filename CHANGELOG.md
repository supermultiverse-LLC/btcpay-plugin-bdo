# Changelog

All notable changes to the Bitcoin Digital Objects plugin.
Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) · Versioning: [SemVer](https://semver.org/).

## [0.20.1] - 2026-12-14

Fixes a misleading error when minting in Hosted mode. 0.20.0 was published as a
pre-release only; this is the version meant for everyone, and it includes
everything listed under 0.20.0.

### Fixed
- **Minting a series no longer reports "Could not create the batch" when it
  worked.** The platform stores a series' image on IPFS before it answers, which
  can take longer than the plugin's 8-second limit for calls to Supermultiverse.
  The plugin gave up, said the series had failed, and a merchant who tried again
  minted and paid for a second, identical series. Mint and series requests now
  wait up to 60 seconds; every other call keeps the 8-second limit.
- If a mint or a series still gets no answer, the plugin no longer says it
  failed. It says it can't tell whether it was created, and asks you to check
  My BDOs before trying again.

## [0.20.0] - 2026-12-14

Keeps the plugin in step with the platform's November security changes and
with current .NET tooling. Requires BTCPay Server 2.4.0 or newer, as before;
checked against 2.4.7.

### Changed
- **New BDO accounts are created with the email code only.** The
  *Create with password* tab is gone: the platform no longer creates accounts
  from a password, because a password alone does not prove the email belongs
  to you. The email code does, and it also works for existing accounts.
  Signing in with an existing password still works.
- **Series descriptions are limited to 2,000 characters.** Every unit of a
  series is now a self-contained object whose description travels inside its
  Bitcoin anchor; the form says so and stops at the limit instead of letting
  the platform refuse the series.
- The README and the User Guide point to this repository (they linked one
  readers could not open), describe installing from the BTCPay plugin
  directory, and state the Lifetime Pass and own-node registration rules as
  they are today.

### Fixed
- After switching between Hosted and your own node, reconnecting with
  **Connect** failed with "Please try again". The platform now asks you to
  approve the new set of permissions first; the plugin says that, and the
  next **Connect** shows the approval screen.
- When the IPFS pinning service is unavailable, a series now reports exactly
  that, and that nothing was charged, instead of a generic error.
- The plugin builds with the current .NET 10 SDK (10.0.4xx), which needs one
  more compile-time reference than earlier SDKs. Nothing new is shipped: the
  package contains the same files.

### Added
- **My BDOs on your own node reads self-contained BDOs.** A BDO whose
  complete object is inside its Bitcoin anchor is shown from your node alone
  (name, image via IPFS, attributes), and its embedded signatures are
  verified locally and summarised in the Info panel. Older BDOs display as
  before.

## [0.19.2] - 2026-08-15

Manifest and documentation only — no behaviour changes.

### Changed
- **Requires BTCPay Server 2.4.0 or newer.** The previous floor of 2.2.0 was
  inherited rather than chosen: the plugin is built and tested against 2.4.x
  and has never been run on 2.2.0, so the manifest was promising a
  compatibility we could not stand behind. The User Guide and README said
  2.2.0 too, which would have sent a merchant on 2.2.0 to an install BTCPay
  refuses.
- The User Guide calls the feature a **claim campaign**, with a note on what
  it was called before and, more usefully, on what did *not* change: the
  public URL is the same, so links already on posters keep working.

## [0.19.1] - 2026-08-15

### Changed
- **"Drops" is now "Claim campaigns"** everywhere a person reads it — the
  merchant panel, the form, the buttons, and the page your visitors land on.
  The old name collided with a different feature elsewhere in the product,
  where a "drop" is something you buy. One word for "pay me for this" and
  "take this for free" was one word too few.
- Claim URLs are unchanged. The route still contains `/drop/`, deliberately:
  merchants have those links printed on QR codes, and a tidier URL is not
  worth a dead poster.
- The event card says whether the door is open, and asks for confirmation
  before you close it. A closed event can be removed from the list.

### Fixed
- Minting while the platform has paused issuance reported "too many
  requests", which invited a retry loop. It now says minting is paused and
  that nothing was charged.
- The ticket-type Remove button said what it removed only in part.

## [0.19.0] - 2026-08-14

Released without release notes; recorded here after the fact.

### Added
- **Say what you are minting.** A BDO can be issued as a *ticket*, a
  *membership* or a *redeemable*, not only as a collectible. The kind is part
  of the signed metadata, so it travels with the object rather than living in
  a database somewhere.
- **Run your door from BTCPay.** An event surface for ticket collections:
  define ticket types, open and close the event, and admit people by
  redeeming their unit — all inside your store.
- **Hand your door to your staff.** Grant another account the right to run
  *your* event without giving them your account. Grants are per collection
  and revocable, and an organiser sees only what running the door requires.
- **Claim campaigns pick a series.** A collection with several series no
  longer forces "all of it or nothing" — choose which series a campaign
  dispenses.

### Changed
- **A collection opens on its series, not on 500 identical rows.** Listing a
  large collection used to mean scrolling past hundreds of rows with the same
  name. It now opens on the groups and you drill in.

### Fixed
- Claim page: very tall artwork pushed the claim button off screen.
- Campaign lists showed every campaign inside every collection.
- The ticket-type picker never loaded.

## [0.18.3] - 2026-07-27

### Added
- **Drops — one QR for a whole audience**: turn N held units of a collection
  into ONE public URL/QR on your own domain. Each person claims their own
  unit with just an email — first come, first served, one per person, units
  dispensed in order with a live "X of N claimed" counter. Optionally gift
  credits to each claimer, funded from your own balance at claim time.
  Close a drop any time; claimed units are untouched. Built for live events.
- **Redeem claim codes from the Receive tab**: paste a `BDO-XXXX` code
  someone sent your Store and the BDO lands directly in the Store's wallet,
  confirmed on My BDOs.
- The Send panel's claim section shows the bare code with its own Copy
  button, and surfaces an already-open link in place (URL + QR + cancel).

### Changed
- Concurrency and live-event hardening: atomic unit assignment under
  concurrent claims, same-account double-claim protection, and a
  venue-grade rate limit on drop pages (audiences share one venue IP).
- Settings shows the contracted plan's full benefits; backend selector
  auto-saves; account state never reads "Connected" while a reconnect is
  needed; redeem success lands on My BDOs with a clear confirmation.
- Custody note is collapsible with per-browser memory.

## [0.17.3] - 2026-07-27

First publicly listed release. Highlights of the 0.13 → 0.17 series:

### Added
- **Email-first activation**: create the Store's BDO account with an email +
  6-digit one-time code, without leaving BTCPay. No password required.
- **In-plugin plans & credits**: purchase Silver/Gold/Diamond (and the
  Lifetime Pass while available) with any Lightning wallet; instant
  activation; credit top-up packages.
- **Tier-differentiated mint pricing**: per-BDO platform fee by plan
  (Silver 400 / Gold 250 / Diamond 100 credits), always shown before paying.
- **Credits-first minting**: single mints and series charge the credit
  balance when it covers the total — no invoice round-trip; Lightning
  fallback otherwise. Cost breakdown lives on the pay button.
- **Series minting**: N unique numbered BDOs anchored in one Bitcoin
  transaction, with a live cost estimate; image upload from device.
- **Claim links (white-label delivery)**: hand a BDO to any customer with a
  link on the merchant's own BTCPay domain — email + one-time code, account
  auto-provisioned; QR and bare-code (copyable) variants; one live link per
  BDO, shown in place with cancel.
- **Claim-code redemption in Receive**: a Store can redeem codes it receives
  directly into its wallet, landing on My BDOs with confirmation.
- **Public verification**: every BDO (single or series unit) serves signed
  metadata, a downloadable proof, its Bitcoin anchor and an IPFS-pinned
  image — verifiability survives sends and claims.
- **Self-custody (BYON)**: mint on your own tapd node; platform registration
  signed with your own Nostr key (Gold+); IPFS pinning and image mirroring.

### Changed
- The account is presented as the Store's **BDO account** everywhere; the
  operator (Supermultiverse) stays named in ToS, custody statements and About.
- Backend selector auto-saves; Save only where credentials need it.
- Collapsible custody note with per-browser memory.

## Earlier (0.1 – 0.12)

Foundations: store-scoped settings with encrypted credentials, Hosted and
BYON backends, OAuth/embedded account connection, My BDOs collection-first
listing, Verify with proof download, Receive addresses, single-mint issuance
and batch minting groundwork. See the release notes of each tag.
