# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.1.0-preview.1] - 2027-01-01

First preview, tested against a scripted transport only (not yet against the TWINT test environment).

### Added
- `TwintClient` for the TWINT Merchant Service SOAP API v10, targets .NET Framework 4.8 and .NET 10.
- Payments: `StartOrder` (QR code, hosted payment page or token only), `MonitorOrder`, `ConfirmOrder`
  (including partial confirmation), `CancelOrder`, `GetOrder`, `FindOrder`.
- Refunds: `ReverseOrderAsync`, full or partial, linked by order UUID or merchant reference.
- Express Checkout: `RequestFastCheckoutCheckIn` with priced shipping methods and customer data scopes,
  `MonitorFastCheckoutCheckIn`, `CancelCheckIn`, `StartFastCheckoutOrder`.
- System: `CheckSystemStatus`, `EnrollCashRegister` (automatic once per client by default),
  `GetCertificateValidity`, `RenewCertificate`.
- `Money` (decimal), enums for every status, typed exceptions for SOAP faults, transport and protocol errors.
- Polling helpers with increasing delay, timeout, tolerance of transient errors and cancellation.
- App switch helpers: Android intent URL, iOS issuer URLs and app list, device detection; QR code data URI reader.
  Strict validation of iOS schemes (`twint-xxx://`), of tokens and of the fallback URL; all values percent-encoded.
- `TwintAddress` parser for the single-string shipping address of the Express Checkout.
- `ScriptedSoapTransport` to test applications without a certificate.
