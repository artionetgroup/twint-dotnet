using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Artionet.Twint.Soap
{
    /// <summary>Namespaces of the TWINT Merchant Service v10.</summary>
    internal static class Ns
    {
        public static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
        public static readonly XNamespace Merchant = "http://service.twint.ch/merchant/types/v10";
        public static readonly XNamespace Base = "http://service.twint.ch/base/types/v10";
        public static readonly XNamespace Header = "http://service.twint.ch/header/types/v10";
        public static readonly XNamespace Fault = "http://service.twint.ch/fault/types/v10";
    }

    /// <summary>Conversion between the enums of this library and the strings of the WSDL.</summary>
    internal static class WireValues
    {
        private static readonly Dictionary<string, OrderStatus> OrderStatuses = new Dictionary<string, OrderStatus>(StringComparer.Ordinal)
        {
            ["IN_PROGRESS"] = OrderStatus.InProgress,
            ["SUCCESS"] = OrderStatus.Success,
            ["FAILURE"] = OrderStatus.Failure,
        };

        private static readonly Dictionary<string, OrderReason> OrderReasons = new Dictionary<string, OrderReason>(StringComparer.Ordinal)
        {
            ["ORDER_OK"] = OrderReason.OrderOk,
            ["ORDER_PARTIAL_OK"] = OrderReason.OrderPartialOk,
            ["ORDER_RECEIVED"] = OrderReason.OrderReceived,
            ["ORDER_PENDING"] = OrderReason.OrderPending,
            ["ORDER_CONFIRMATION_PENDING"] = OrderReason.OrderConfirmationPending,
            ["GENERAL_ERROR"] = OrderReason.GeneralError,
            ["CLIENT_TIMEOUT"] = OrderReason.ClientTimeout,
            ["MERCHANT_ABORT"] = OrderReason.MerchantAbort,
            ["CUSTOMER_ABORT"] = OrderReason.CustomerAbort,
            ["CLIENT_ABORT"] = OrderReason.ClientAbort,
            ["ISSUER_ABORT"] = OrderReason.IssuerAbort,
        };

        private static readonly Dictionary<string, PairingStatus> PairingStatuses = new Dictionary<string, PairingStatus>(StringComparer.Ordinal)
        {
            ["NO_PAIRING"] = PairingStatus.NoPairing,
            ["PAIRING_IN_PROGRESS"] = PairingStatus.PairingInProgress,
            ["PAIRING_ACTIVE"] = PairingStatus.PairingActive,
        };

        private static readonly Dictionary<string, OrderKind> OrderKinds = new Dictionary<string, OrderKind>(StringComparer.Ordinal)
        {
            ["PAYMENT_IMMEDIATE"] = OrderKind.PaymentImmediate,
            ["PAYMENT_DEFERRED"] = OrderKind.PaymentDeferred,
            ["PAYMENT_RECURRING"] = OrderKind.PaymentRecurring,
            ["REVERSAL"] = OrderKind.Reversal,
            ["CREDIT"] = OrderKind.Credit,
        };

        private static readonly Dictionary<string, TerminalProblem> TerminalProblems = new Dictionary<string, TerminalProblem>(StringComparer.Ordinal)
        {
            ["INVALID_MCC"] = TerminalProblem.InvalidMcc,
            ["INVALID_STATUS"] = TerminalProblem.InvalidStatus,
            ["INVALID_IBAN"] = TerminalProblem.InvalidIban,
            ["IBAN_NOT_UNIQUE"] = TerminalProblem.IbanNotUnique,
            ["SYSTEM"] = TerminalProblem.System,
        };

        public static OrderStatus ParseOrderStatus(string? value) => Lookup(OrderStatuses, value, OrderStatus.Unknown);

        public static OrderReason ParseOrderReason(string? value) => Lookup(OrderReasons, value, OrderReason.Unknown);

        public static PairingStatus ParsePairingStatus(string? value) => Lookup(PairingStatuses, value, PairingStatus.Unknown);

        public static OrderKind ParseOrderKind(string? value) => Lookup(OrderKinds, value, OrderKind.Unknown);

        public static TerminalProblem ParseTerminalProblem(string? value) => Lookup(TerminalProblems, value, TerminalProblem.Unknown);

        public static SystemStatus ParseSystemStatus(string? value) =>
            value?.Trim() switch
            {
                "OK" => SystemStatus.Ok,
                "ERROR" => SystemStatus.Error,
                _ => SystemStatus.Unknown,
            };

        public static string ToWire(OrderKind kind) =>
            kind switch
            {
                OrderKind.PaymentImmediate => "PAYMENT_IMMEDIATE",
                OrderKind.PaymentDeferred => "PAYMENT_DEFERRED",
                OrderKind.PaymentRecurring => "PAYMENT_RECURRING",
                OrderKind.Reversal => "REVERSAL",
                OrderKind.Credit => "CREDIT",
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported order kind."),
            };

        public static string ToWire(PostingType type) => type == PostingType.Money ? "MONEY" : "GOODS";

        public static string ToWire(PaymentAuthorizationType type) => type == PaymentAuthorizationType.PreAuth ? "PRE_AUTH" : "FINAL_AUTH";

        public static string ToWire(CashRegisterType type) =>
            type switch
            {
                CashRegisterType.Epos => "EPOS",
                CashRegisterType.Mpos => "MPOS",
                CashRegisterType.PosServiced => "POS-Serviced",
                CashRegisterType.PosSelfservice => "POS-Selfservice",
                CashRegisterType.PosVendingMachine => "POS-VendingMachine",
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported cash register type."),
            };

        public static string ToWire(CancelCheckInReason reason) =>
            reason switch
            {
                CancelCheckInReason.PaymentAbort => "PAYMENT_ABORT",
                CancelCheckInReason.InvalidPairing => "INVALID_PAIRING",
                CancelCheckInReason.OtherPaymentMethod => "OTHER_PAYMENT_METHOD",
                CancelCheckInReason.NoPaymentNeeded => "NO_PAYMENT_NEEDED",
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unsupported reason."),
            };

        public static IEnumerable<string> ToWire(CustomerDataScopes scopes)
        {
            // Same order as the official SDK (alphabetical).
            if ((scopes & CustomerDataScopes.DateOfBirth) != 0) yield return ScopeDateOfBirth;
            if ((scopes & CustomerDataScopes.Email) != 0) yield return ScopeEmail;
            if ((scopes & CustomerDataScopes.PhoneNumber) != 0) yield return ScopePhoneNumber;
            if ((scopes & CustomerDataScopes.ShippingAddress) != 0) yield return ScopeShippingAddress;
        }

        public const string ScopeShippingAddress = "shipping_address";
        public const string ScopeEmail = "email";
        public const string ScopePhoneNumber = "phone_number";
        public const string ScopeDateOfBirth = "date_of_birth";

        private static T Lookup<T>(Dictionary<string, T> map, string? value, T fallback)
        {
            if (value == null) return fallback;
            return map.TryGetValue(value.Trim(), out var result) ? result : fallback;
        }
    }
}
