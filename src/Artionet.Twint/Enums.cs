using System;

namespace Artionet.Twint
{
    /// <summary>Overall status of an order (<c>OrderStatus/Status</c>).</summary>
    public enum OrderStatus
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>IN_PROGRESS</c>: the order is not final yet.</summary>
        InProgress,
        /// <summary><c>SUCCESS</c>: the order is final and successful.</summary>
        Success,
        /// <summary><c>FAILURE</c>: the order is final and failed (declined, cancelled, expired...).</summary>
        Failure,
    }

    /// <summary>Detailed reason of an order status (<c>OrderStatus/Reason</c>).</summary>
    public enum OrderReason
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>ORDER_OK</c>.</summary>
        OrderOk,
        /// <summary><c>ORDER_PARTIAL_OK</c>.</summary>
        OrderPartialOk,
        /// <summary><c>ORDER_RECEIVED</c>: created, the customer has not scanned the code yet.</summary>
        OrderReceived,
        /// <summary><c>ORDER_PENDING</c>: the customer has to approve the payment in the app.</summary>
        OrderPending,
        /// <summary><c>ORDER_CONFIRMATION_PENDING</c>: authorized, the merchant has to confirm (or cancel) the order.</summary>
        OrderConfirmationPending,
        /// <summary><c>GENERAL_ERROR</c>.</summary>
        GeneralError,
        /// <summary><c>CLIENT_TIMEOUT</c>: the order expired.</summary>
        ClientTimeout,
        /// <summary><c>MERCHANT_ABORT</c>: cancelled by the merchant.</summary>
        MerchantAbort,
        /// <summary><c>CUSTOMER_ABORT</c>: declined or cancelled by the customer.</summary>
        CustomerAbort,
        /// <summary><c>CLIENT_ABORT</c>.</summary>
        ClientAbort,
        /// <summary><c>ISSUER_ABORT</c>: refused by the issuer (bank).</summary>
        IssuerAbort,
    }

    /// <summary>Pairing status between the cash register and the customer's app.</summary>
    public enum PairingStatus
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>NO_PAIRING</c>: no (more) pairing, for example the customer cancelled.</summary>
        NoPairing,
        /// <summary><c>PAIRING_IN_PROGRESS</c>: waiting for the customer.</summary>
        PairingInProgress,
        /// <summary><c>PAIRING_ACTIVE</c>: the customer is paired.</summary>
        PairingActive,
    }

    /// <summary>Kind of order (<c>Order/@type</c>).</summary>
    public enum OrderKind
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>PAYMENT_IMMEDIATE</c>.</summary>
        PaymentImmediate,
        /// <summary><c>PAYMENT_DEFERRED</c>.</summary>
        PaymentDeferred,
        /// <summary><c>PAYMENT_RECURRING</c>.</summary>
        PaymentRecurring,
        /// <summary><c>REVERSAL</c>: refund of a previous payment.</summary>
        Reversal,
        /// <summary><c>CREDIT</c>.</summary>
        Credit,
    }

    /// <summary>Posting type (<c>PostingType</c>).</summary>
    public enum PostingType
    {
        /// <summary><c>GOODS</c>: sale of goods or services (the usual case).</summary>
        Goods = 0,
        /// <summary><c>MONEY</c>.</summary>
        Money,
    }

    /// <summary>Authorization type of a payment.</summary>
    public enum PaymentAuthorizationType
    {
        /// <summary><c>FINAL_AUTH</c>: authorization of the final amount (default).</summary>
        FinalAuth = 0,
        /// <summary><c>PRE_AUTH</c>: pre-authorization of a maximum amount, confirmed later.</summary>
        PreAuth,
    }

    /// <summary>How TWINT renders the payment for the customer.</summary>
    public enum PaymentRendering
    {
        /// <summary>Nothing requested: the caller only uses the numeric token.</summary>
        None = 0,
        /// <summary><c>QRCodeRendering=true</c>: TWINT returns a QR code image (custom UI).</summary>
        QrCode,
        /// <summary><c>PaymentLayerRendering=PAYMENT_PAGE</c>: TWINT returns a URL to its hosted payment page.</summary>
        PaymentPage,
    }

    /// <summary>Type of cash register, for <c>EnrollCashRegister</c>.</summary>
    public enum CashRegisterType
    {
        /// <summary><c>EPOS</c>: web shop (the usual case for e-commerce).</summary>
        Epos = 0,
        /// <summary><c>MPOS</c>.</summary>
        Mpos,
        /// <summary><c>POS-Serviced</c>.</summary>
        PosServiced,
        /// <summary><c>POS-Selfservice</c>.</summary>
        PosSelfservice,
        /// <summary><c>POS-VendingMachine</c>.</summary>
        PosVendingMachine,
    }

    /// <summary>Reason given when a check-in is cancelled.</summary>
    public enum CancelCheckInReason
    {
        /// <summary><c>PAYMENT_ABORT</c>: the customer or the shop aborted the payment (default).</summary>
        PaymentAbort = 0,
        /// <summary><c>INVALID_PAIRING</c>.</summary>
        InvalidPairing,
        /// <summary><c>OTHER_PAYMENT_METHOD</c>.</summary>
        OtherPaymentMethod,
        /// <summary><c>NO_PAYMENT_NEEDED</c>.</summary>
        NoPaymentNeeded,
    }

    /// <summary>Result of <c>CheckSystemStatus</c>.</summary>
    public enum SystemStatus
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>OK</c>.</summary>
        Ok,
        /// <summary><c>ERROR</c>.</summary>
        Error,
    }

    /// <summary>Customer data an Express Checkout can request (<c>RequestedScopes</c>).</summary>
    [Flags]
    public enum CustomerDataScopes
    {
        /// <summary>No data.</summary>
        None = 0,
        /// <summary><c>shipping_address</c>.</summary>
        ShippingAddress = 1,
        /// <summary><c>email</c>.</summary>
        Email = 2,
        /// <summary><c>phone_number</c>.</summary>
        PhoneNumber = 4,
        /// <summary><c>date_of_birth</c>.</summary>
        DateOfBirth = 8,
        /// <summary>All of the above.</summary>
        All = ShippingAddress | Email | PhoneNumber | DateOfBirth,
    }

    /// <summary>Problem reported for a terminal by <c>EnrollCashRegister</c>.</summary>
    public enum TerminalProblem
    {
        /// <summary>A value this library does not know yet.</summary>
        Unknown = 0,
        /// <summary><c>INVALID_MCC</c>.</summary>
        InvalidMcc,
        /// <summary><c>INVALID_STATUS</c>.</summary>
        InvalidStatus,
        /// <summary><c>INVALID_IBAN</c>.</summary>
        InvalidIban,
        /// <summary><c>IBAN_NOT_UNIQUE</c>.</summary>
        IbanNotUnique,
        /// <summary><c>SYSTEM</c>.</summary>
        System,
    }

    /// <summary>Mobile platform detected from a user agent, for the app switch.</summary>
    public enum DeviceType
    {
        /// <summary>Desktop or unknown: show the QR code.</summary>
        Other = 0,
        /// <summary>iPhone or iPad: offer the list of TWINT apps (one per issuer).</summary>
        Ios,
        /// <summary>Android: a single intent URL opens the installed TWINT app.</summary>
        Android,
    }
}
