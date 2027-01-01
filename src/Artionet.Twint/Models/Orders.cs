using System;
using System.Collections.Generic;

namespace Artionet.Twint
{
    /// <summary>Identifies an order either by its TWINT UUID or by the merchant's own reference.</summary>
    public readonly struct OrderReference : IEquatable<OrderReference>
    {
        private OrderReference(Guid? orderUuid, string? merchantTransactionReference)
        {
            OrderUuid = orderUuid;
            MerchantTransactionReference = merchantTransactionReference;
        }

        /// <summary>TWINT UUID of the order, when the reference is by UUID.</summary>
        public Guid? OrderUuid { get; }

        /// <summary>Merchant reference, when the reference is by merchant reference.</summary>
        public string? MerchantTransactionReference { get; }

        /// <summary>By TWINT UUID.</summary>
        public static OrderReference ByUuid(Guid orderUuid)
        {
            if (orderUuid == Guid.Empty) throw new ArgumentException("Empty order UUID.", nameof(orderUuid));
            return new OrderReference(orderUuid, null);
        }

        /// <summary>By merchant transaction reference (max. 50 characters).</summary>
        public static OrderReference ByMerchantReference(string merchantTransactionReference)
        {
            TwintValidation.MerchantReference(merchantTransactionReference, nameof(merchantTransactionReference));
            return new OrderReference(null, merchantTransactionReference.Trim());
        }

        /// <summary>Implicit conversion from a TWINT order UUID.</summary>
        public static implicit operator OrderReference(Guid orderUuid) => ByUuid(orderUuid);

        /// <inheritdoc />
        public bool Equals(OrderReference other) => OrderUuid == other.OrderUuid && MerchantTransactionReference == other.MerchantTransactionReference;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is OrderReference other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => OrderUuid?.GetHashCode() ?? MerchantTransactionReference?.GetHashCode() ?? 0;

        /// <inheritdoc />
        public override string ToString() => OrderUuid?.ToString("D") ?? "ref:" + MerchantTransactionReference;

        internal void EnsureSet()
        {
            if (OrderUuid == null && MerchantTransactionReference == null)
            {
                throw new ArgumentException("The order reference is empty: use OrderReference.ByUuid or OrderReference.ByMerchantReference.");
            }
        }
    }

    /// <summary>Parameters of a payment (<c>StartOrder</c>).</summary>
    public sealed class StartOrderRequest
    {
        /// <summary>Creates a payment request.</summary>
        /// <param name="merchantTransactionReference">Unique reference in the shop, for example the order number (max. 50 characters).</param>
        /// <param name="amount">Amount to pay.</param>
        public StartOrderRequest(string merchantTransactionReference, Money amount)
        {
            MerchantTransactionReference = merchantTransactionReference;
            Amount = amount;
        }

        /// <summary>Unique reference in the shop (max. 50 characters).</summary>
        public string MerchantTransactionReference { get; set; }

        /// <summary>Amount to pay.</summary>
        public Money Amount { get; set; }

        /// <summary>
        /// When <c>true</c> (default, as the official SDK), the authorized order waits for <see cref="TwintClient.ConfirmOrderAsync"/>:
        /// the shop confirms only once it has recorded the order. When <c>false</c>, TWINT completes it directly.
        /// </summary>
        public bool ConfirmationNeeded { get; set; } = true;

        /// <summary>QR code image (default), hosted payment page, or token only.</summary>
        public PaymentRendering Rendering { get; set; } = PaymentRendering.QrCode;

        /// <summary>Posting type, <see cref="Twint.PostingType.Goods"/> by default.</summary>
        public PostingType PostingType { get; set; } = PostingType.Goods;

        /// <summary>Optional authorization type (omitted when <c>null</c>: final authorization).</summary>
        public PaymentAuthorizationType? AuthorizationType { get; set; }

        /// <summary>Optional URL of the electronic receipt (max. 250 characters).</summary>
        public string? EReceiptUrl { get; set; }

        /// <summary>Optional URL of the order details (max. 250 characters).</summary>
        public string? OrderDetailsUrl { get; set; }

        /// <summary>Optional notification URL, only with <see cref="PaymentRendering.PaymentPage"/> (max. 250 characters).</summary>
        public string? OrderUpdateNotificationUrl { get; set; }
    }

    /// <summary>One payment method used by an order (<c>PaymentAmount</c>).</summary>
    public sealed class PaymentAmount
    {
        internal PaymentAmount(string paymentMethod, Money amount)
        {
            PaymentMethod = paymentMethod;
            Amount = amount;
        }

        /// <summary>Payment method as given by TWINT, for example <c>DEBIT</c>.</summary>
        public string PaymentMethod { get; }

        /// <summary>Amount paid with this method.</summary>
        public Money Amount { get; }
    }

    /// <summary>State of a TWINT order, as returned by StartOrder, MonitorOrder, ConfirmOrder, CancelOrder, GetOrder.</summary>
    public sealed class TwintOrder
    {
        /// <summary>TWINT UUID of the order.</summary>
        public Guid OrderUuid { get; internal set; }

        /// <summary>Merchant reference.</summary>
        public string? MerchantTransactionReference { get; internal set; }

        /// <summary>Kind of order, when TWINT returns it (not in the StartOrder answer).</summary>
        public OrderKind Kind { get; internal set; }

        /// <summary>Overall status.</summary>
        public OrderStatus Status { get; internal set; }

        /// <summary>Numeric status code returned by TWINT.</summary>
        public int? StatusCode { get; internal set; }

        /// <summary>Detailed reason.</summary>
        public OrderReason Reason { get; internal set; }

        /// <summary>Raw reason text, useful when <see cref="Reason"/> is <see cref="OrderReason.Unknown"/>.</summary>
        public string? ReasonText { get; internal set; }

        /// <summary>Numeric reason code returned by TWINT.</summary>
        public int? ReasonCode { get; internal set; }

        /// <summary>Requested amount. For StartOrder, the amount of the request.</summary>
        public Money RequestedAmount { get; internal set; }

        /// <summary>Authorized amount, once authorized.</summary>
        public Money? AuthorizedAmount { get; internal set; }

        /// <summary>Fee, when TWINT returns it.</summary>
        public Money? Fee { get; internal set; }

        /// <summary>Whether the order waits for the merchant's confirmation.</summary>
        public bool? ConfirmationNeeded { get; internal set; }

        /// <summary>Pairing status, when returned.</summary>
        public PairingStatus? PairingStatus { get; internal set; }

        /// <summary>Numeric token the customer types in the app (and the content of the QR code).</summary>
        public int? Token { get; internal set; }

        /// <summary>QR code image rendered by TWINT, with <see cref="PaymentRendering.QrCode"/>.</summary>
        public QrCodeImage? QrCode { get; internal set; }

        /// <summary>Hosted payment page, with <see cref="PaymentRendering.PaymentPage"/>.</summary>
        public Uri? TwintUrl { get; internal set; }

        /// <summary>API token, when returned.</summary>
        public string? ApiToken { get; internal set; }

        /// <summary>Customer relation UUID, when returned.</summary>
        public Guid? CustomerRelationUuid { get; internal set; }

        /// <summary>Creation time.</summary>
        public DateTimeOffset? CreationTimestamp { get; internal set; }

        /// <summary>Processing time.</summary>
        public DateTimeOffset? ProcessingTimestamp { get; internal set; }

        /// <summary>Payment methods used.</summary>
        public IReadOnlyList<PaymentAmount> PaymentAmounts { get; internal set; } = Array.Empty<PaymentAmount>();

        /// <summary>Final and successful.</summary>
        public bool IsSuccessful => Status == OrderStatus.Success;

        /// <summary>Final and failed (declined, cancelled, expired, refused...).</summary>
        public bool IsFailed => Status == OrderStatus.Failure;

        /// <summary>Not final yet.</summary>
        public bool IsPending => Status == OrderStatus.InProgress;

        /// <summary>Authorized, waiting for <see cref="TwintClient.ConfirmOrderAsync"/> or <see cref="TwintClient.CancelOrderAsync"/>.</summary>
        public bool IsConfirmationPending => Status == OrderStatus.InProgress && Reason == OrderReason.OrderConfirmationPending;

        /// <summary>Waiting for the customer (scan, token entry or approval in the app).</summary>
        public bool RequiresCustomerAction =>
            Status == OrderStatus.InProgress && (Reason == OrderReason.OrderPending || Reason == OrderReason.OrderReceived);

        /// <summary>Expired (<see cref="OrderReason.ClientTimeout"/>).</summary>
        public bool IsExpired => Status == OrderStatus.Failure && Reason == OrderReason.ClientTimeout;

        /// <summary>Content to encode in a QR code drawn by the caller: the numeric token, as the official plugins do.</summary>
        public string? QrCodePayload => Token?.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <inheritdoc />
        public override string ToString() => $"{OrderUuid:D} {Status}/{Reason} {RequestedAmount}";
    }

    /// <summary>Result of <c>GetCertificateValidity</c>.</summary>
    public sealed class CertificateValidity
    {
        internal CertificateValidity(DateTime expiryDate, bool renewalAllowed)
        {
            ExpiryDate = expiryDate;
            RenewalAllowed = renewalAllowed;
        }

        /// <summary>Expiry date of the merchant certificate.</summary>
        public DateTime ExpiryDate { get; }

        /// <summary>Whether <see cref="TwintClient.RenewCertificateAsync"/> is allowed now.</summary>
        public bool RenewalAllowed { get; }

        /// <summary>Days left from <paramref name="today"/>.</summary>
        public int DaysLeft(DateTime today) => (int)Math.Floor((ExpiryDate.Date - today.Date).TotalDays);
    }

    /// <summary>New certificate returned by <c>RenewCertificate</c>. The caller stores it where it keeps secrets.</summary>
    public sealed class RenewedCertificate
    {
        internal RenewedCertificate(byte[] pkcs12, DateTimeOffset expirationDate)
        {
            _pkcs12 = pkcs12;
            ExpirationDate = expirationDate;
        }

        private readonly byte[] _pkcs12;

        /// <summary>Expiration of the new certificate.</summary>
        public DateTimeOffset ExpirationDate { get; }

        /// <summary>A copy of the PKCS#12 (.p12) content, protected by the password given to the renewal.</summary>
        public byte[] GetPkcs12() => (byte[])_pkcs12.Clone();
    }

    /// <summary>Terminal returned by <c>EnrollCashRegister</c>.</summary>
    public sealed class EnrolledTerminal
    {
        internal EnrolledTerminal(Guid? terminalUuid, string? terminalExternalId, IReadOnlyList<TerminalProblem> problems)
        {
            TerminalUuid = terminalUuid;
            TerminalExternalId = terminalExternalId;
            Problems = problems;
        }

        /// <summary>TWINT UUID of the terminal.</summary>
        public Guid? TerminalUuid { get; }

        /// <summary>External id of the terminal.</summary>
        public string? TerminalExternalId { get; }

        /// <summary>Problems reported (empty when the terminal is fine).</summary>
        public IReadOnlyList<TerminalProblem> Problems { get; }
    }

    /// <summary>Result of <c>EnrollCashRegister</c>.</summary>
    public sealed class CashRegisterEnrollment
    {
        internal CashRegisterEnrollment(Guid? exchangeId, IReadOnlyList<EnrolledTerminal> terminals)
        {
            ExchangeId = exchangeId;
            Terminals = terminals;
        }

        /// <summary>Exchange id from the message header of the answer.</summary>
        public Guid? ExchangeId { get; }

        /// <summary>Terminals of the merchant.</summary>
        public IReadOnlyList<EnrolledTerminal> Terminals { get; }
    }
}
