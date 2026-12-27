# Phase C — Payment QR, E-receipt, Auto-update (2026-12-23)

Implemented as Application-layer services only (no WinForms wiring yet, no
real merchant API). Registered Scoped in `DependencyInjection.cs`.

## 1. KBZPay / WavePay QR — `Services/PaymentQrService.cs`

- `IPaymentQrService.BuildPayload(provider, amount, invoiceRef)` builds an
  EMVCo merchant-presented TLV payload: dynamic point-of-initiation (12),
  merchant account template (26), currency 104 (MMK), exact amount (54),
  country MM, merchant name/city, invoice ref in additional data (62/01),
  CRC16-CCITT (63). `ParsePayload` verifies CRC + fields (tests/tooling).
- Merchant config is placeholder in `appsettings.json` → `PaymentQr`
  (`KbzMerchantAccountId/Name`, `WaveMerchantAccountId/Name`, city, expiry).
  The Globally Unique Identifiers (`com.kbzpay.merchant`,
  `com.wavemoney.merchant`) are placeholders too. **Before go-live:** Leo
  completes KBZPay/WavePay merchant onboarding and fills in the real
  account id, name and GUI each provider assigns; then scan-test both apps
  for correct amount + invoice ref (NEXT-PLAN Phase C verify step).
- While unconfigured, `BuildPayload` throws instead of showing an
  unscannable QR.
- Manual-confirm flow: `CreateSession` → Pending (default 15 min expiry) →
  cashier confirms after seeing the money arrive
  (`Confirm(cashier, providerTxnRef?, now)`), or Cancel. Terminal states
  reject further transitions (no double-confirm); confirming after expiry
  marks the session Expired and requires a fresh QR. No merchant API is
  called; automatic verification waits for merchant accounts.

## 2. E-receipt — `Services/EReceiptShareService.cs`

- `BuildReceiptText` renders a 36-column receipt (Myanmar shop/product/
  customer names intact, totals, paid/change, payment method).
- `BuildShareLinks(data, customerPhone?)`:
  - Telegram share picker: `https://t.me/share/url?url=&text=<encoded>`
  - Viber forward picker: `viber://forward?text=<encoded>`
  - With a Myanmar mobile number (normalized `09…` → `+95 9…`): direct
    chat links `https://t.me/+95…` and `viber://chat?number=…`.
    Telegram cannot prefill text to a specific user, so the cashier pastes
    the receipt there; the share-picker link prefills.
- The cashier opens the link and presses send — no customer data leaves
  the device except what the cashier sends.
- `BuildReceiptPdf` produces a dependency-free single-page PDF; Myanmar is
  UTF-16BE + ToUnicode (copies/searches correctly, glyph rendering depends
  on viewer font fallback since no font is embedded). Text links are the
  primary path.

## 3. Auto-update — `Services/AutoUpdateService.cs`

- `CheckForUpdateAsync(currentVersion)` queries GitHub Releases
  (`Update:Repository`, default `MMNext-Org/MMNext-POS`, `/releases/latest`),
  picks the `win-x64` ZIP asset, compares SemVer (prerelease-aware), and
  reads the expected SHA-256 from the release notes or a `*sha256*` /
  `*checksum*` asset when published. **Release process note:** publish the
  ZIP's SHA-256 in the release notes (or a SHA256SUMS asset) so downloads
  are verified.
- Checking never throws — offline/error returns `CheckFailed`, POS startup
  is never blocked. `Update:Enabled=false` disables entirely.
- `DownloadAndVerifyAsync` downloads only on explicit user action, verifies
  SHA-256 when published (mismatch deletes the file and throws), and
  returns the path. **Nothing is installed silently**; `BuildPromptMessage`
  is the prompt text, the user runs the installer/replaces the folder, and
  the previous version stays runnable until they switch.

## Still to do (Windows, with Leo)

- WinForms wiring: QR display dialog on NewSale (render payload with a QR
  renderer), e-receipt share buttons after sale, update prompt on startup.
- Real KBZPay/WavePay merchant onboarding values + scan test in both apps.
- Receipt open test in Viber/Telegram with Myanmar text.
- Old-build update test against a real GitHub release tag.
