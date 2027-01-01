using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Artionet.Twint.Soap;

namespace Artionet.Twint
{
    /// <summary>
    /// Client of the TWINT Merchant Service (SOAP, version 10). Thread-safe; create one per merchant and cash register and reuse it.
    /// </summary>
    public sealed class TwintClient : IDisposable
    {
        /// <summary>Version of this library, sent by default as <c>ClientSoftwareVersion</c>.</summary>
        public const string LibraryVersion = "0.1.0";

        private static readonly XNamespace M = Ns.Merchant;
        private static readonly XNamespace B = Ns.Base;

        private readonly TwintClientOptions _options;
        private readonly ISoapTransport _transport;
        private readonly IDisposable? _ownedTransport;
        private readonly Func<Guid> _messageId;
        private readonly SemaphoreSlim _enrollLock = new SemaphoreSlim(1, 1);
        private volatile bool _enrolled;

        /// <summary>Creates a client on a given transport (an <see cref="HttpSoapTransport"/>, or a fake transport in tests).</summary>
        public TwintClient(TwintClientOptions options, ISoapTransport transport)
            : this(options, transport, owned: null)
        {
        }

        private TwintClient(TwintClientOptions options, ISoapTransport transport, IDisposable? owned)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _options.Validate();
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _ownedTransport = owned;
            _messageId = options.MessageIdGenerator ?? Guid.NewGuid;
        }

        /// <summary>
        /// Creates a client that calls TWINT over HTTPS with the merchant certificate. The caller loads the certificate
        /// (from the .p12 file and its password, kept in its own secret store) and keeps ownership of it.
        /// </summary>
        public static TwintClient Create(TwintClientOptions options, X509Certificate2 certificate)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var http = TwintHttpClientFactory.Create(certificate, options.RequestTimeout);
            var transport = new HttpSoapTransport(http, ownsClient: true);
            return new TwintClient(options, transport, transport);
        }

        /// <summary>The options of this client.</summary>
        public TwintClientOptions Options => _options;

        internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = (delay, ct) => Task.Delay(delay, ct);

        internal Func<DateTimeOffset> UtcNow { get; set; } = () => DateTimeOffset.UtcNow;

        // ---------------------------------------------------------------- system

        /// <summary><c>CheckSystemStatus</c>: checks that TWINT answers and accepts the certificate.</summary>
        public async Task<SystemStatus> CheckSystemStatusAsync(CancellationToken cancellationToken = default)
        {
            var response = await CallAsync("CheckSystemStatus", new XElement(M + "CheckSystemStatusRequestElement", MerchantInformation()), cancellationToken).ConfigureAwait(false);
            return WireValues.ParseSystemStatus(response.Text("Status"));
        }

        /// <summary><c>EnrollCashRegister</c>: registers the cash register of the options. Safe to call more than once.</summary>
        public async Task<CashRegisterEnrollment> EnrollCashRegisterAsync(
            CashRegisterType type = CashRegisterType.Epos,
            string? formerCashRegisterId = null,
            CancellationToken cancellationToken = default)
        {
            var body = new XElement(M + "EnrollCashRegisterRequestElement",
                MerchantInformation(),
                new XElement(M + "CashRegisterType", WireValues.ToWire(type)),
                formerCashRegisterId == null ? null : new XElement(M + "FormerCashRegisterId", formerCashRegisterId));
            var response = await CallAsync("EnrollCashRegister", body, cancellationToken).ConfigureAwait(false);
            _enrolled = true;

            var terminals = response.Children("Terminal")
                .Select(t => new EnrolledTerminal(
                    t.OptionalGuid("TerminalUuid"),
                    t.Text("TerminalExternalId"),
                    t.Children("Status").Select(s => WireValues.ParseTerminalProblem(s.Value)).ToList()))
                .ToList();
            return new CashRegisterEnrollment(response.Child("MessageHeader").OptionalGuid("ExchangeId"), terminals);
        }

        /// <summary><c>GetCertificateValidity</c>: expiry date of the merchant certificate and whether it can be renewed.</summary>
        public async Task<CertificateValidity> GetCertificateValidityAsync(CancellationToken cancellationToken = default)
        {
            var body = new XElement(M + "GetCertificateValidityRequestElement", MerchantIdentification());
            var response = await CallAsync("GetCertificateValidity", body, cancellationToken).ConfigureAwait(false);
            var expiry = ParseXmlDate(response.RequiredText("CertificateExpiryDate"), "CertificateExpiryDate");
            var allowed = response.OptionalBool("RenewalAllowed") ?? false;
            return new CertificateValidity(expiry, allowed);
        }

        /// <summary>
        /// <c>RenewCertificate</c>: asks TWINT for a new certificate protected by <paramref name="newCertificatePassword"/>.
        /// The password is sent once (UTF-8, base64 as required by the WSDL) and not kept. Store the result in your secret store.
        /// </summary>
        public async Task<RenewedCertificate> RenewCertificateAsync(string newCertificatePassword, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(newCertificatePassword)) throw new ArgumentException("A password is required.", nameof(newCertificatePassword));
            var body = new XElement(M + "RenewCertificateRequestElement",
                MerchantIdentification(),
                new XElement(M + "CertificatePassword", Convert.ToBase64String(Encoding.UTF8.GetBytes(newCertificatePassword))));
            var response = await CallAsync("RenewCertificate", body, cancellationToken).ConfigureAwait(false);
            byte[] pkcs12;
            try
            {
                pkcs12 = Convert.FromBase64String(response.RequiredText("MerchantCertificate"));
            }
            catch (FormatException ex)
            {
                throw new TwintProtocolException("The renewed certificate is not valid base64.", ex);
            }

            var expiration = response.OptionalDateTime("ExpirationDate")
                ?? throw new TwintProtocolException("Missing ExpirationDate in RenewCertificate.");
            return new RenewedCertificate(pkcs12, expiration);
        }

        // ---------------------------------------------------------------- orders

        /// <summary><c>StartOrder</c>: starts a payment. Show <see cref="TwintOrder.QrCode"/> or the token, then poll.</summary>
        public async Task<TwintOrder> StartOrderAsync(StartOrderRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            TwintValidation.MerchantReference(request.MerchantTransactionReference, nameof(request.MerchantTransactionReference));
            if (request.Amount.IsZero) throw new ArgumentException("The amount of a payment must be greater than zero.", nameof(request));
            TwintValidation.OptionalUrl(request.EReceiptUrl, nameof(request.EReceiptUrl));
            TwintValidation.OptionalUrl(request.OrderDetailsUrl, nameof(request.OrderDetailsUrl));
            TwintValidation.OptionalUrl(request.OrderUpdateNotificationUrl, nameof(request.OrderUpdateNotificationUrl));
            if (request.OrderUpdateNotificationUrl != null && request.Rendering != PaymentRendering.PaymentPage)
            {
                throw new ArgumentException("OrderUpdateNotificationUrl is only allowed with the payment page rendering.", nameof(request));
            }

            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var order = OrderElement(OrderKind.PaymentImmediate, request.ConfirmationNeeded, request.PostingType, request.Amount,
                request.MerchantTransactionReference.Trim(), link: null, request.EReceiptUrl, request.OrderDetailsUrl, request.AuthorizationType);
            var body = StartOrderBody(order, new XElement(M + "UnidentifiedCustomer", "true"), request.Rendering, request.OrderUpdateNotificationUrl);
            var response = await CallAsync("StartOrder", body, cancellationToken).ConfigureAwait(false);
            return ParseStartOrder(response, request.MerchantTransactionReference.Trim(), request.Amount, OrderKind.PaymentImmediate);
        }

        /// <summary><c>MonitorOrder</c>: reads the current state of an order. See also <see cref="WaitForOrderAsync"/>.</summary>
        public async Task<TwintOrder> MonitorOrderAsync(OrderReference order, bool waitForResponse = false, CancellationToken cancellationToken = default)
        {
            order.EnsureSet();
            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var body = new XElement(M + "MonitorOrderRequestElement",
                MerchantInformation(),
                ReferenceElements(order, "OrderUuid"),
                new XElement(M + "WaitForResponse", waitForResponse ? "true" : "false"));
            var response = await CallAsync("MonitorOrder", body, cancellationToken).ConfigureAwait(false);
            var result = ParseOrder(response.Required("Order"));
            result.PairingStatus = WireValues.ParsePairingStatus(response.Text("PairingStatus"));
            result.CustomerRelationUuid = response.OptionalGuid("CustomerRelationUuid");
            return result;
        }

        /// <summary>
        /// <c>ConfirmOrder</c>: confirms an authorized order (<see cref="TwintOrder.IsConfirmationPending"/>).
        /// Use <paramref name="partial"/> to confirm less than the authorized amount (pre-authorization).
        /// </summary>
        public async Task<TwintOrder> ConfirmOrderAsync(OrderReference order, Money amount, bool partial = false, CancellationToken cancellationToken = default)
        {
            order.EnsureSet();
            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var body = new XElement(M + "ConfirmOrderRequestElement",
                MerchantInformation(),
                ReferenceElements(order, "OrderUuid"),
                AmountElement(M + "RequestedAmount", amount),
                new XElement(M + "PartialConfirmation", partial ? "true" : "false"));
            var response = await CallAsync("ConfirmOrder", body, cancellationToken).ConfigureAwait(false);
            return ParseOrder(response.Required("Order"));
        }

        /// <summary>
        /// <c>CancelOrder</c>: cancels an order that is not final yet (waiting for the customer or for confirmation).
        /// A final order raises <see cref="TwintStatusTransitionException"/>: refund it with <see cref="ReverseOrderAsync"/>.
        /// </summary>
        public async Task<TwintOrder> CancelOrderAsync(OrderReference order, CancellationToken cancellationToken = default)
        {
            order.EnsureSet();
            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var body = new XElement(M + "CancelOrderRequestElement",
                MerchantInformation(),
                ReferenceElements(order, "OrderUuid"));
            var response = await CallAsync("CancelOrder", body, cancellationToken).ConfigureAwait(false);
            return ParseOrder(response.Required("Order"));
        }

        /// <summary>
        /// Refund (<c>StartOrder</c> of type REVERSAL linked to the original order). Partial refunds: pass a smaller amount;
        /// several partial refunds are possible up to the paid amount, each with its own <paramref name="reversalReference"/>.
        /// </summary>
        /// <param name="reversalReference">New unique merchant reference for this refund (max. 50 characters).</param>
        /// <param name="originalOrder">The paid order.</param>
        /// <param name="amount">Amount to refund.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        public async Task<TwintOrder> ReverseOrderAsync(string reversalReference, OrderReference originalOrder, Money amount, CancellationToken cancellationToken = default)
        {
            TwintValidation.MerchantReference(reversalReference, nameof(reversalReference));
            originalOrder.EnsureSet();
            if (amount.IsZero) throw new ArgumentException("The amount of a refund must be greater than zero.", nameof(amount));
            if (originalOrder.MerchantTransactionReference != null
                && string.Equals(originalOrder.MerchantTransactionReference, reversalReference.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException("The refund needs its own reference, different from the original order.", nameof(reversalReference));
            }

            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var link = new XElement(M + "Link", ReferenceElements(originalOrder, "OrderUuid"));
            var order = OrderElement(OrderKind.Reversal, confirmationNeeded: false, PostingType.Goods, amount, reversalReference.Trim(), link, null, null, null);
            var body = StartOrderBody(order, new XElement(M + "UnidentifiedCustomer", "true"), PaymentRendering.None, null);
            var response = await CallAsync("StartOrder", body, cancellationToken).ConfigureAwait(false);
            return ParseStartOrder(response, reversalReference.Trim(), amount, OrderKind.Reversal);
        }

        /// <summary><c>GetOrder</c>: reads an order by its TWINT UUID.</summary>
        public async Task<TwintOrder> GetOrderAsync(Guid orderUuid, CancellationToken cancellationToken = default)
        {
            var body = new XElement(M + "GetOrderRequestElement", MerchantIdentification(), new XElement(M + "OrderUuid", orderUuid.ToString("D")));
            var response = await CallAsync("GetOrder", body, cancellationToken).ConfigureAwait(false);
            var order = ParseOrder(response.Required("Order"));
            order.ApiToken = response.Text("ApiToken");
            return order;
        }

        /// <summary><c>FindOrder</c> by period, for reconciliation.</summary>
        public Task<IReadOnlyList<TwintOrder>> FindOrdersAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
        {
            if (to < from) throw new ArgumentException("The end of the period is before its start.", nameof(to));
            return FindOrdersAsync(new object[]
            {
                new XElement(M + "SearchStartDate", from.ToString("yyyy-MM-dd'T'HH:mm:ss.fffK", CultureInfo.InvariantCulture)),
                new XElement(M + "SearchEndDate", to.ToString("yyyy-MM-dd'T'HH:mm:ss.fffK", CultureInfo.InvariantCulture)),
            }, cancellationToken);
        }

        /// <summary><c>FindOrder</c> by reference.</summary>
        public Task<IReadOnlyList<TwintOrder>> FindOrdersAsync(OrderReference order, CancellationToken cancellationToken = default)
        {
            order.EnsureSet();
            return FindOrdersAsync(new object[] { ReferenceElements(order, "OrderUuid") }, cancellationToken);
        }

        private async Task<IReadOnlyList<TwintOrder>> FindOrdersAsync(object[] criteria, CancellationToken cancellationToken)
        {
            var body = new XElement(M + "FindOrderRequestElement",
                MerchantIdentification(),
                new XElement(M + "CashRegisterId", _options.CashRegisterId),
                criteria);
            var response = await CallAsync("FindOrder", body, cancellationToken).ConfigureAwait(false);
            return response.Children("Order").Select(ParseOrder).ToList();
        }

        // ---------------------------------------------------------------- Express Checkout

        /// <summary>
        /// <c>RequestFastCheckoutCheckIn</c>: starts an Express Checkout. Show the QR code (or switch to the app), then poll
        /// <see cref="MonitorFastCheckoutCheckInAsync"/> until the customer has chosen the shipping and shared the data.
        /// </summary>
        public async Task<FastCheckoutCheckIn> RequestFastCheckoutCheckInAsync(FastCheckoutCheckInRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.Scopes == CustomerDataScopes.None)
            {
                throw new ArgumentException("The WSDL requires at least one requested scope.", nameof(request));
            }

            if (request.ShippingMethods.Count > 20) throw new ArgumentException("At most 20 shipping methods.", nameof(request));
            if (request.ShippingMethods.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count() != request.ShippingMethods.Count)
            {
                throw new ArgumentException("Shipping method ids must be unique.", nameof(request));
            }

            foreach (var method in request.ShippingMethods)
            {
                if (method.Amount.Currency != request.NetAmount.Currency)
                {
                    throw new ArgumentException("The shipping methods must use the currency of the cart.", nameof(request));
                }
            }

            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var body = new XElement(M + "RequestFastCheckoutCheckInRequestElement",
                MerchantInformation(),
                AmountElement(M + "NetAmount", request.NetAmount),
                WireValues.ToWire(request.Scopes).Select(s => new XElement(M + "RequestedScopes", s)),
                request.ShippingMethods.Select(m => new XElement(M + "ShippingMethods",
                    new XElement(M + "ShippingMethodId", m.Id),
                    new XElement(M + "ShippingMethodLabel", m.Label),
                    m.Description == null ? null : new XElement(M + "ShippingMethodDescription", m.Description),
                    AmountElement(M + "ShippingMethodAmount", m.Amount))),
                request.Rendering == PaymentRendering.QrCode ? new XElement(M + "QRCodeRendering", "true") : null,
                request.Rendering == PaymentRendering.PaymentPage ? new XElement(M + "PaymentLayerRendering", "PAYMENT_PAGE") : null);
            var response = await CallAsync("RequestFastCheckoutCheckIn", body, cancellationToken).ConfigureAwait(false);

            var notification = response.Required("CheckInNotification");
            var token = response.Required("Token");
            return new FastCheckoutCheckIn
            {
                PairingUuid = notification.OptionalGuid("PairingUuid")
                    ?? throw new TwintProtocolException("Missing PairingUuid in RequestFastCheckoutCheckIn."),
                PairingStatus = WireValues.ParsePairingStatus(notification.Text("PairingStatus")),
                DisplayToken = token.RequiredText("DisplayToken"),
                ApiToken = token.Text("APIToken") ?? string.Empty,
                TokenQrCode = ParseQr(token.Text("QRCodeImage")),
                QrCode = ParseQr(response.Text("QRCode")),
                TwintUrl = ParseUrl(response.Text("TwintURL")),
            };
        }

        /// <summary><c>MonitorFastCheckoutCheckIn</c>: reads the state of an Express Checkout. See also <see cref="WaitForFastCheckoutCheckInAsync"/>.</summary>
        public async Task<FastCheckoutState> MonitorFastCheckoutCheckInAsync(Guid pairingUuid, bool waitForResponse = false, CancellationToken cancellationToken = default)
        {
            var body = new XElement(M + "MonitorFastCheckoutCheckInRequestElement",
                MerchantInformation(),
                new XElement(M + "PairingUuid", pairingUuid.ToString("D")),
                new XElement(M + "WaitForResponse", waitForResponse ? "true" : "false"));
            var response = await CallAsync("MonitorFastCheckoutCheckIn", body, cancellationToken).ConfigureAwait(false);
            var notification = response.Required("CheckInNotification");
            var customerData = response.Child("CustomerData");
            CustomerData? data = null;
            if (customerData != null)
            {
                var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var field in customerData.Children("Field"))
                {
                    var name = field.Text("Name");
                    if (!string.IsNullOrEmpty(name)) fields[name!] = field.Text("Value") ?? string.Empty;
                }

                data = new CustomerData(fields);
            }

            return new FastCheckoutState
            {
                PairingUuid = notification.OptionalGuid("PairingUuid") ?? pairingUuid,
                PairingStatus = WireValues.ParsePairingStatus(notification.Text("PairingStatus")),
                ShippingMethodId = NullIfEmpty(response.Text("ShippingMethodId")),
                CustomerData = data,
            };
        }

        /// <summary><c>CancelCheckIn</c>: cancels an Express Checkout (or a pairing) that did not lead to an order.</summary>
        public async Task CancelCheckInAsync(Guid pairingUuid, CancelCheckInReason reason = CancelCheckInReason.PaymentAbort, CancellationToken cancellationToken = default)
        {
            var body = new XElement(M + "CancelCheckInRequestElement",
                MerchantInformation(),
                new XElement(M + "Reason", WireValues.ToWire(reason)),
                new XElement(M + "PairingUuid", pairingUuid.ToString("D")));
            var response = await CallAsync("CancelCheckIn", body, cancellationToken).ConfigureAwait(false);
            var status = response.Text("Status");
            if (!string.Equals(status, "OK", StringComparison.Ordinal))
            {
                throw new TwintOperationFailedException("CancelCheckIn", "TWINT could not cancel the check-in (status " + (status ?? "empty") + ").");
            }
        }

        /// <summary>
        /// <c>StartOrder</c> for a paired Express Checkout. <paramref name="amount"/> includes the chosen shipping
        /// (see <see cref="FastCheckoutCheckInRequest.TotalFor"/>). Then poll the order as for a regular payment.
        /// </summary>
        public async Task<TwintOrder> StartFastCheckoutOrderAsync(
            Guid pairingUuid,
            string merchantTransactionReference,
            Money amount,
            bool confirmationNeeded = true,
            CancellationToken cancellationToken = default)
        {
            TwintValidation.MerchantReference(merchantTransactionReference, nameof(merchantTransactionReference));
            if (amount.IsZero) throw new ArgumentException("The amount of a payment must be greater than zero.", nameof(amount));
            await EnsureEnrolledAsync(cancellationToken).ConfigureAwait(false);
            var order = OrderElement(OrderKind.PaymentImmediate, confirmationNeeded, PostingType.Goods, amount, merchantTransactionReference.Trim(), null, null, null, null);
            var body = StartOrderBody(order, new XElement(M + "PairingUuid", pairingUuid.ToString("D")), PaymentRendering.None, null);
            var response = await CallAsync("StartOrder", body, cancellationToken).ConfigureAwait(false);
            return ParseStartOrder(response, merchantTransactionReference.Trim(), amount, OrderKind.PaymentImmediate);
        }

        // ---------------------------------------------------------------- polling

        /// <summary>
        /// Polls <c>MonitorOrder</c> with an increasing delay until the order is final or waits for the merchant's
        /// confirmation. Throws <see cref="TwintPollingTimeoutException"/> when <see cref="PollingPolicy.Timeout"/> is reached
        /// (then cancel the order), and <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> fires.
        /// </summary>
        public Task<TwintOrder> WaitForOrderAsync(OrderReference order, PollingPolicy? policy = null, CancellationToken cancellationToken = default) =>
            TwintPolling.PollAsync(
                ct => MonitorOrderAsync(order, false, ct),
                o => !o.IsPending || o.IsConfirmationPending,
                policy ?? PollingPolicy.Payment,
                cancellationToken,
                Delay,
                UtcNow);

        /// <summary>
        /// Polls <c>MonitorFastCheckoutCheckIn</c> until the customer accepted (<see cref="FastCheckoutState.IsPaired"/>)
        /// or aborted (<see cref="FastCheckoutState.IsAborted"/>).
        /// </summary>
        public Task<FastCheckoutState> WaitForFastCheckoutCheckInAsync(Guid pairingUuid, PollingPolicy? policy = null, CancellationToken cancellationToken = default) =>
            TwintPolling.PollAsync(
                ct => MonitorFastCheckoutCheckInAsync(pairingUuid, false, ct),
                s => !s.IsPending,
                policy ?? PollingPolicy.ExpressCheckout,
                cancellationToken,
                Delay,
                UtcNow);

        /// <inheritdoc />
        public void Dispose()
        {
            _ownedTransport?.Dispose();
            _enrollLock.Dispose();
        }

        // ---------------------------------------------------------------- helpers

        private async Task EnsureEnrolledAsync(CancellationToken cancellationToken)
        {
            if (!_options.AutoEnrollCashRegister || _enrolled) return;
            await _enrollLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!_enrolled) await EnrollCashRegisterAsync(CashRegisterType.Epos, null, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _enrollLock.Release();
            }
        }

        private async Task<XElement> CallAsync(string action, XElement body, CancellationToken cancellationToken)
        {
            var envelope = SoapEnvelope.Build(_messageId(), _options.ClientSoftwareName, _options.ClientSoftwareVersion, body);
            var request = new SoapRequest(_options.Environment.SoapEndpoint, action, envelope);
            var response = await _transport.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return SoapEnvelope.ReadBody(response, action, action + "ResponseElement");
        }

        private XElement MerchantInformation() =>
            new XElement(M + "MerchantInformation",
                _options.MerchantUuid.HasValue
                    ? new XElement(B + "MerchantUuid", _options.MerchantUuid.Value.ToString("D"))
                    : new XElement(B + "MerchantAliasId", _options.MerchantAliasId),
                new XElement(B + "CashRegisterId", _options.CashRegisterId),
                _options.ServiceAgentUuid.HasValue ? new XElement(B + "ServiceAgentUuid", _options.ServiceAgentUuid.Value.ToString("D")) : null);

        private XElement MerchantIdentification() =>
            _options.MerchantUuid.HasValue
                ? new XElement(M + "MerchantUuid", _options.MerchantUuid.Value.ToString("D"))
                : new XElement(M + "MerchantAliasId", _options.MerchantAliasId);

        private static XElement ReferenceElements(OrderReference order, string uuidElement) =>
            order.OrderUuid.HasValue
                ? new XElement(M + uuidElement, order.OrderUuid.Value.ToString("D"))
                : new XElement(M + "MerchantTransactionReference", order.MerchantTransactionReference);

        private static XElement AmountElement(XName name, Money amount) =>
            new XElement(name,
                new XElement(B + "Amount", amount.ToXmlAmount()),
                new XElement(B + "Currency", amount.Currency));

        private static XElement OrderElement(
            OrderKind kind,
            bool confirmationNeeded,
            PostingType postingType,
            Money amount,
            string merchantReference,
            XElement? link,
            string? eReceiptUrl,
            string? orderDetailsUrl,
            PaymentAuthorizationType? authorizationType) =>
            new XElement(M + "Order",
                new XAttribute("type", WireValues.ToWire(kind)),
                new XAttribute("confirmationNeeded", confirmationNeeded ? "true" : "false"),
                new XElement(M + "PostingType", WireValues.ToWire(postingType)),
                AmountElement(M + "RequestedAmount", amount),
                new XElement(M + "MerchantTransactionReference", merchantReference),
                eReceiptUrl == null ? null : new XElement(M + "EReceiptUrl", eReceiptUrl),
                link,
                orderDetailsUrl == null ? null : new XElement(M + "OrderDetailsUrl", orderDetailsUrl),
                authorizationType == null ? null : new XElement(M + "PaymentAuthorizationType", WireValues.ToWire(authorizationType.Value)));

        private XElement StartOrderBody(XElement order, XElement customer, PaymentRendering rendering, string? notificationUrl) =>
            new XElement(M + "StartOrderRequestElement",
                MerchantInformation(),
                order,
                customer,
                rendering == PaymentRendering.QrCode ? new XElement(M + "QRCodeRendering", "true") : null,
                rendering == PaymentRendering.PaymentPage ? new XElement(M + "PaymentLayerRendering", "PAYMENT_PAGE") : null,
                rendering == PaymentRendering.PaymentPage && notificationUrl != null ? new XElement(M + "OrderUpdateNotificationURL", notificationUrl) : null);

        private static TwintOrder ParseStartOrder(XElement response, string merchantReference, Money amount, OrderKind kind)
        {
            var status = response.Required("OrderStatus");
            var order = new TwintOrder
            {
                OrderUuid = response.RequiredGuid("OrderUuid"),
                MerchantTransactionReference = merchantReference,
                Kind = kind,
                RequestedAmount = amount,
                PairingStatus = WireValues.ParsePairingStatus(response.Text("PairingStatus")),
                QrCode = ParseQr(response.Text("QRCode")),
                TwintUrl = ParseUrl(response.Text("TwintURL")),
                ApiToken = response.Text("ApiToken"),
                CustomerRelationUuid = response.Child("CustomerInformation").OptionalGuid("CustomerRelationUuid"),
            };
            ApplyStatus(order, status);
            var token = response.Text("Token");
            if (!string.IsNullOrEmpty(token))
            {
                order.Token = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                    ? value
                    : throw new TwintProtocolException("Invalid numeric token '" + token + "'.");
            }

            return order;
        }

        private static TwintOrder ParseOrder(XElement element)
        {
            var confirmation = element.Attribute("confirmationNeeded")?.Value;
            var order = new TwintOrder
            {
                OrderUuid = element.RequiredGuid("Uuid"),
                MerchantTransactionReference = element.Text("MerchantTransactionReference"),
                Kind = WireValues.ParseOrderKind(element.Attribute("type")?.Value),
                ConfirmationNeeded = confirmation == null ? (bool?)null : System.Xml.XmlConvert.ToBoolean(confirmation),
                RequestedAmount = element.RequiredMoney("RequestedAmount"),
                AuthorizedAmount = element.OptionalMoney("AuthorizedAmount"),
                Fee = element.OptionalMoney("Fee"),
                CreationTimestamp = element.OptionalDateTime("CreationTimestamp"),
                ProcessingTimestamp = element.OptionalDateTime("ProcessingTimestamp"),
                PaymentAmounts = element.Children("PaymentAmount")
                    .Select(p => new PaymentAmount(p.Text("PaymentMethod") ?? string.Empty, p.RequiredMoney("Amount")))
                    .ToList(),
            };
            ApplyStatus(order, element.Required("Status"));
            return order;
        }

        private static void ApplyStatus(TwintOrder order, XElement status)
        {
            var statusElement = status.Required("Status");
            var reasonElement = status.Child("Reason");
            order.Status = WireValues.ParseOrderStatus(statusElement.Value);
            order.StatusCode = statusElement.CodeAttribute();
            order.Reason = WireValues.ParseOrderReason(reasonElement?.Value);
            order.ReasonText = reasonElement?.Value.Trim();
            order.ReasonCode = reasonElement.CodeAttribute();
        }

        private static QrCodeImage? ParseQr(string? value) =>
            string.IsNullOrEmpty(value) ? null : QrCodeImage.TryParse(value, out var image) ? image : throw new TwintProtocolException("Invalid QR code data URI.");

        private static Uri? ParseUrl(string? value) =>
            string.IsNullOrEmpty(value) ? null : Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : throw new TwintProtocolException("Invalid TwintURL '" + value + "'.");

        private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

        private static DateTime ParseXmlDate(string value, string name)
        {
            // xs:date may carry a time zone (2027-05-31+02:00): keep the date part.
            var datePart = value.Length >= 10 ? value.Substring(0, 10) : value;
            return DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : throw new TwintProtocolException("Invalid date '" + value + "' in " + name + ".");
        }
    }
}
