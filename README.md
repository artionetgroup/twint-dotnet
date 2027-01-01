# Artionet.Twint

Unofficial .NET client for the **TWINT Merchant Service** (SOAP API, version 10): payments, Express Checkout,
refunds, certificate management, polling and mobile app switch, for .NET Framework 4.8 and .NET 10.

> **Not affiliated with TWINT AG.** This is an independent open-source library by Artionet. TWINT is a trademark of
> TWINT AG; the name only describes the API this library talks to. The WSDL files come from the official TWINT PHP SDK
> (MIT) and are credited in [NOTICE](NOTICE).

> ⚠️ **Status: preview – not yet validated against the TWINT test environment. Do not use in production yet.**
> Every operation is covered by tests against a scripted transport that replays messages validated against the
> official WSDL, but the library has not been run against a real TWINT environment so far.

- Targets `net48` and `net10.0`. No dependency outside the framework.
- Async API, `CancellationToken` everywhere, `decimal` amounts, enums for statuses, typed exceptions.
- Mutual TLS with the merchant certificate (.p12) that **you** load: the library never stores it nor its password.
- Polling helpers (TWINT sends no webhook), app-switch URLs for iOS and Android, QR code content.

[Français](#résumé-en-français) · [Deutsch](#zusammenfassung-auf-deutsch)

## Installation

The NuGet package will be published once the library has been validated against the TWINT test environment.
Until then, build it from source:

```
git clone https://github.com/artionetgroup/twint-dotnet.git
dotnet build -c Release
```

(Not published on NuGet yet: until then, reference `src/Artionet.Twint/Artionet.Twint.csproj`.)

## Quick start: a payment

```csharp
using System.Security.Cryptography.X509Certificates;
using Artionet.Twint;

var options = new TwintClientOptions
{
    Environment = TwintEnvironment.Test,          // or Production, or TwintEnvironment.Custom(uri)
    MerchantUuid = Guid.Parse("..."),             // store UUID from the TWINT portal
    CashRegisterId = "webshop-1",                 // one stable id per shop
    ClientSoftwareName = "MyShop",
    ClientSoftwareVersion = "4.2",
};

// You load the certificate from your own secret store. .NET 10:
using var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password);
// .NET Framework 4.8: new X509Certificate2(path, password, X509KeyStorageFlags.MachineKeySet)

using var twint = TwintClient.Create(options, certificate);

var order = await twint.StartOrderAsync(new StartOrderRequest("SO-1001", Money.Chf(49.90m)));
// Show order.QrCode.DataUri in an <img>, or order.Token for manual entry.

order = await twint.WaitForOrderAsync(order.OrderUuid);         // polls MonitorOrder
if (order.IsConfirmationPending)
{
    // Record the order in your shop first, then confirm. If that fails, CancelOrderAsync instead.
    order = await twint.ConfirmOrderAsync(order.OrderUuid, order.RequestedAmount);
}

if (order.IsSuccessful) { /* paid */ }
else if (order.IsExpired) { /* the customer did not react in time */ }
else if (order.IsFailed) { /* declined or cancelled: order.Reason tells which */ }
```

`ConfirmationNeeded` is `true` by default (as in the official SDK): TWINT authorizes, the shop confirms once the order
is saved. Set it to `false` to let TWINT complete the payment directly. `Rendering = PaymentRendering.PaymentPage`
returns `order.TwintUrl`, a page hosted by TWINT, instead of a QR code.

## Express Checkout

The customer starts from the product page or the cart, picks a shipping method and shares the requested data in the
TWINT app; the shop then charges the total.

```csharp
var cart = new FastCheckoutCheckInRequest(
    netAmount: Money.Chf(84.50m),                  // cart without shipping
    scopes: CustomerDataScopes.ShippingAddress | CustomerDataScopes.Email
          | CustomerDataScopes.PhoneNumber | CustomerDataScopes.DateOfBirth,
    shippingMethods: new[]
    {
        new ShippingMethod("post-priority", "Post Priority", Money.Chf(9m), "Next working day"),
        new ShippingMethod("pickup", "Retrait en magasin", Money.ZeroChf),
    });

var checkIn = await twint.RequestFastCheckoutCheckInAsync(cart);
// Show checkIn.BestQrCode (or switch to the app with checkIn.DisplayToken).

var state = await twint.WaitForFastCheckoutCheckInAsync(checkIn.PairingUuid);
if (!state.IsPaired) return;                       // cancelled or expired

TwintAddress? address = state.CustomerData?.ShippingAddress;   // John|Doe|Street 1|8004|Zürich|CH, parsed
int? age = state.CustomerData?.AgeOn(DateTime.Today);          // age checks (alcohol: 16 / 18)

var total = cart.TotalFor(state.ShippingMethodId);             // net amount + chosen shipping
var order = await twint.StartFastCheckoutOrderAsync(checkIn.PairingUuid, "SO-2001", total);
order = await twint.WaitForOrderAsync(order.OrderUuid);
if (order.IsConfirmationPending) order = await twint.ConfirmOrderAsync(order.OrderUuid, total);
```

If the customer leaves, call `CancelCheckInAsync(checkIn.PairingUuid)`. Shipping labels are reduced to the characters
TWINT accepts (Latin-1, punctuation, currency signs): `Łódź 🚚` becomes `ódz`.

`TwintAddress.TryParse` reads the single string TWINT returns (`first|last|street|postal code|city|country`), trims the
fields, accepts an empty first name (companies) and keeps extra separators in the street. When it cannot read the
address, `CustomerData.ShippingAddress` is `null` and `RawShippingAddress` keeps the original.

## Refunds

```csharp
// Full or partial: each refund has its own merchant reference.
var refund = await twint.ReverseOrderAsync("SO-1001-R1", originalOrderUuid, Money.Chf(10m));
var second = await twint.ReverseOrderAsync("SO-1001-R2", OrderReference.ByMerchantReference("SO-1001"), Money.Chf(5m));
```

An order that is not final yet is cancelled with `CancelOrderAsync`; a final one is refunded.

## Certificate

TWINT authenticates the shop with a client certificate (PKCS#12, `.p12`) and its password, downloaded from the TWINT
merchant portal.

- Keep the file and the password in your secret store (Azure Key Vault, Windows certificate store, environment
  variables of the host...). Never in the repository nor in plain configuration files.
- Load it yourself and pass the `X509Certificate2` to `TwintClient.Create` or `TwintHttpClientFactory`. The library
  keeps only the reference given to the `HttpClientHandler`; it never writes the certificate nor reads a password.
- On Windows/IIS (.NET Framework 4.8), SChannel needs a persisted key: load with `X509KeyStorageFlags.MachineKeySet`
  (or import the certificate in the machine store and give the application pool access to its private key).
  `EphemeralKeySet` works on Linux and macOS only.
- Watch the expiry: `GetCertificateValidityAsync()` returns the date and whether renewal is allowed;
  `RenewCertificateAsync(newPassword)` returns the new `.p12` bytes (`GetPkcs12()`), to store in your secret store.

You can also bring your own `HttpClient` (proxy, logging, `IHttpClientFactory`):

```csharp
var http = new HttpClient(TwintHttpClientFactory.CreateHandler(certificate));
var twint = new TwintClient(options, new HttpSoapTransport(http));
```

## Polling

The SOAP API has no webhook: the shop asks for the state. `WaitForOrderAsync` and `WaitForFastCheckoutCheckInAsync`
call TWINT with an increasing delay (2 s growing by 1.5 up to 10 s, close to the intervals of the official plugins), tolerate up to three
network or TWINT system errors in a row, and stop:

- on a final state (or `OrderConfirmationPending` for payments, so that you confirm);
- with `TwintPollingTimeoutException` after `Timeout` (5 minutes for payments, 10 for Express Checkout); its
  `LastResult` holds the last state. Cancel the order or the check-in then;
- with `OperationCanceledException` when your `CancellationToken` fires (for example when the HTTP request of the
  browser is aborted).

```csharp
var policy = new PollingPolicy { InitialDelay = TimeSpan.FromSeconds(1), MaxDelay = TimeSpan.FromSeconds(5), Timeout = TimeSpan.FromMinutes(3) };
var order = await twint.WaitForOrderAsync(orderUuid, policy, cancellationToken);

// Any other condition:
var result = await TwintPolling.PollAsync(ct => twint.MonitorOrderAsync(orderUuid, false, ct), o => !o.IsPending, policy, cancellationToken);
```

In a web shop, prefer polling from the browser (a short endpoint that calls `MonitorOrderAsync` once) or from a
background job, rather than holding a request thread for minutes.

## Mobile app switch and QR code

```csharp
switch (TwintAppSwitch.DetectDevice(Request.Headers["User-Agent"]))
{
    case DeviceType.Android:
        var url = TwintAppSwitch.BuildAndroidIntentUrl(order.Token!.Value);     // intent://payment#Intent;...;end
        break;
    case DeviceType.Ios:
        // One TWINT app per bank on iOS: offer the list (cache it, it is public and changes rarely).
        var apps = await TwintAppSwitch.GetIosAppSchemesAsync(httpClient, TwintEnvironment.Test);
        var links = apps.Select(a => (a.DisplayName, TwintAppSwitch.BuildIosAppUrl(a, order.Token!.Value)));
        break;
    default:
        // Desktop: show the QR code.
        break;
}
```

- The iOS list is filtered: only schemes of the form `twint-xxx://` are kept (no `javascript:` or `http:` from a
  tampered list). Tokens must be 1 to 64 letters, digits, `-` or `_`; every value in the URLs is percent-encoded
  (the iOS JSON too, where the PHP SDK sends it decoded).
- `order.QrCode` / `checkIn.BestQrCode` is the PNG rendered by TWINT, as a data URI (`DataUri`, `GetBytes()`).
- To draw the code yourself (SVG, your colours), encode `order.QrCodePayload` (the numeric token) or
  `checkIn.QrCodePayload` (the display token) with any QR library. This library has no graphics dependency.

## Errors

| Exception | When |
|---|---|
| `TwintValidationException` | Invalid input reported by TWINT (`InvalidMerchant`, `InvalidAmount`, `InvalidShippingMethod`...) |
| `TwintStatusTransitionException` | The order is not in a state that allows the operation (for example cancel a paid order) |
| `TwintPaymentRefusedException` | Authorization refused, insufficient funds, account locked |
| `TwintReversalException` | Refund refused (amount too high...) |
| `TwintPairingException` | Pairing errors, another order active on the cash register |
| `TwintCertificateRenewalException` | Renewal refused or not allowed yet |
| `TwintSystemException` | Technical error at TWINT (`IsTransient`, can be retried) |
| `TwintFaultException` | Base class of the above, with `Fault.Name`, `ErrorCode`, `ErrorStatus`, `Fault.DetailDescription` |
| `TwintTransportException` | Network, TLS, HTTP error page (`HttpStatusCode`, `ResponseBody`) |
| `TwintProtocolException` | The answer is SOAP but not what the WSDL describes |
| `TwintOperationFailedException` | An operation answered with status `ERROR` (`CancelCheckIn`) |
| `TwintPollingTimeoutException` | The polling helper gave up (`LastResult`) |

Invalid arguments (empty reference, more than 50 characters, zero amount, more than two decimals...) raise
`ArgumentException` before any call.

## Testing your integration

`Artionet.Twint.Testing.ScriptedSoapTransport` replays prepared answers per SOAP action and records the requests:

```csharp
var transport = new ScriptedSoapTransport()
    .SetDefault("EnrollCashRegister", enrollXml)
    .Enqueue("StartOrder", startOrderXml)
    .Enqueue("MonitorOrder", successXml);
var twint = new TwintClient(options, transport);
```

The demo (`samples/ConsoleDemo`) runs a payment, an Express Checkout and a partial refund against a simulated TWINT:

```
dotnet run --project samples/ConsoleDemo
```

With a test certificate, set `TWINT_MERCHANT_UUID`, `TWINT_CERT_PATH` and `TWINT_CERT_PASSWORD` in the environment
(never in a file of the repository) and run it with `-- --live`.

## Operations

| SOAP operation | Method |
|---|---|
| `CheckSystemStatus` | `CheckSystemStatusAsync` |
| `EnrollCashRegister` | `EnrollCashRegisterAsync` (automatic before the first order, `AutoEnrollCashRegister`) |
| `GetCertificateValidity` / `RenewCertificate` | `GetCertificateValidityAsync` / `RenewCertificateAsync` |
| `StartOrder` | `StartOrderAsync`, `ReverseOrderAsync` (type REVERSAL), `StartFastCheckoutOrderAsync` |
| `MonitorOrder` / `ConfirmOrder` / `CancelOrder` | `MonitorOrderAsync` / `ConfirmOrderAsync` / `CancelOrderAsync` |
| `GetOrder` / `FindOrder` | `GetOrderAsync` / `FindOrdersAsync` |
| `RequestFastCheckoutCheckIn` / `MonitorFastCheckoutCheckIn` / `CancelCheckIn` | `RequestFastCheckoutCheckInAsync` / `MonitorFastCheckoutCheckInAsync` / `CancelCheckInAsync` |

Not covered yet: the POS operations `RequestCheckIn` and `MonitorCheckIn`, and User on File
(`*AndUofRegistration`, `IsUofConnectionActive`).

## Design notes

- **Hand-written SOAP client.** The API is a dozen document/literal operations. WCF (`System.ServiceModel`) is
  heavy on .NET 10 and differs from .NET Framework; generated proxies are large and awkward with the `xs:choice`
  constructs of this WSDL. `System.Xml.Linq` and `HttpClient` give full control of namespaces, SOAP faults and
  timeouts, with no dependency. The tests validate every request against the XSD to keep the two in line.
- **Direct `net48` and `net10.0` targets** rather than `netstandard2.0`: no facade assemblies on .NET Framework,
  TLS settings per platform, and the two runtimes that matter are both tested.

## Building

```
dotnet build
dotnet test                              # net10.0 everywhere, net48 on Windows
```

## License

MIT, see [LICENSE](LICENSE). The WSDL and XSD in `wsdl/v10/` are by TWINT AG, under MIT, see [NOTICE](NOTICE).

---

## Résumé en français

Bibliothèque .NET open source (MIT) pour l'API marchand de TWINT (SOAP, version 10), **sans lien avec TWINT AG**.
Elle cible .NET Framework 4.8 et .NET 10, sans dépendance externe.

- **Paiement** : `StartOrderAsync` (code QR, page hébergée ou jeton), `WaitForOrderAsync` (interrogation régulière à
  délai croissant), `ConfirmOrderAsync`, `CancelOrderAsync`.
- **Express Checkout** : `RequestFastCheckoutCheckInAsync` avec les modes de livraison déjà chiffrés et les données
  demandées (adresse, e-mail, téléphone, date de naissance), `WaitForFastCheckoutCheckInAsync`,
  `StartFastCheckoutOrderAsync` pour le montant total (`TotalFor`), `CancelCheckInAsync`.
- **Remboursement** total ou partiel : `ReverseOrderAsync`, une référence par remboursement.
- **Certificat** : vous chargez le `.p12` depuis votre coffre-fort de secrets ; la bibliothèque ne stocke jamais ni le
  certificat ni son mot de passe. `GetCertificateValidityAsync` et `RenewCertificateAsync` pour le renouvellement.
- **Mobile** : URL Android et iOS pour ouvrir l'application TWINT, contenu du code QR à dessiner soi-même.
- Montants en `decimal` (`Money.Chf(49.90m)`), statuts en enum, exceptions typées.
- Démonstration : `dotnet run --project samples/ConsoleDemo`.

## Zusammenfassung auf Deutsch

Open-Source-Bibliothek (MIT) für die Händler-API von TWINT (SOAP, Version 10), **nicht mit der TWINT AG verbunden**.
Sie unterstützt .NET Framework 4.8 und .NET 10, ohne externe Abhängigkeiten.

- **Zahlung**: `StartOrderAsync` (QR-Code, gehostete Seite oder Token), `WaitForOrderAsync` (Abfrage mit wachsendem
  Intervall), `ConfirmOrderAsync`, `CancelOrderAsync`.
- **Express Checkout**: `RequestFastCheckoutCheckInAsync` mit bereits berechneten Versandarten und den gewünschten
  Daten (Adresse, E-Mail, Telefon, Geburtsdatum), `WaitForFastCheckoutCheckInAsync`, `StartFastCheckoutOrderAsync`
  mit dem Gesamtbetrag (`TotalFor`), `CancelCheckInAsync`.
- **Rückerstattung** ganz oder teilweise: `ReverseOrderAsync`, eine eigene Referenz pro Rückerstattung.
- **Zertifikat**: Sie laden die `.p12`-Datei aus Ihrem Secret Store; die Bibliothek speichert weder das Zertifikat
  noch das Passwort. `GetCertificateValidityAsync` und `RenewCertificateAsync` für die Erneuerung.
- **Mobile**: Android- und iOS-URLs zum Öffnen der TWINT-App, Inhalt des QR-Codes zum selbst Zeichnen.
- Beträge als `decimal` (`Money.Chf(49.90m)`), Status als Enum, typisierte Exceptions.
- Demo: `dotnet run --project samples/ConsoleDemo`.
