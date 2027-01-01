using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Artionet.Twint
{
    /// <summary>Content of a SOAP fault returned by TWINT.</summary>
    public sealed class TwintFault
    {
        /// <summary>Creates a fault description.</summary>
        public TwintFault(string? name, string? faultCode, string? faultString, string? code, string? status, string? detailCode, string? detailDescription)
        {
            Name = name;
            FaultCode = faultCode;
            FaultString = faultString;
            Code = code;
            Status = status;
            DetailCode = detailCode;
            DetailDescription = detailDescription;
            Kind = Soap.FaultClassifier.Classify(name, code, status);
        }

        /// <summary>Local name of the fault element in <c>detail</c>, for example <c>StatusTransitionError</c>.</summary>
        public string? Name { get; }

        /// <summary>SOAP <c>faultcode</c>, for example <c>soap:Server</c>.</summary>
        public string? FaultCode { get; }

        /// <summary>SOAP <c>faultstring</c>.</summary>
        public string? FaultString { get; }

        /// <summary><c>ErrorCode/Code</c>, for example <c>1200</c>.</summary>
        public string? Code { get; }

        /// <summary><c>ErrorCode/Status</c>, for example <c>STATUS_TRANSITION_ERROR</c>.</summary>
        public string? Status { get; }

        /// <summary><c>ErrorCode/DetailCode</c>.</summary>
        public string? DetailCode { get; }

        /// <summary><c>ErrorCode/DetailDescription</c>.</summary>
        public string? DetailDescription { get; }

        /// <summary>Category of the fault.</summary>
        public TwintFaultKind Kind { get; }
    }
}

namespace Artionet.Twint.Soap
{
    internal static class FaultClassifier
    {
        private static readonly Dictionary<string, TwintFaultKind> ByElement = new Dictionary<string, TwintFaultKind>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemError"] = TwintFaultKind.System,
            ["InvalidParameter"] = TwintFaultKind.Validation,
            ["InvalidMerchant"] = TwintFaultKind.Validation,
            ["InvalidCashRegister"] = TwintFaultKind.Validation,
            ["InvalidAmount"] = TwintFaultKind.Validation,
            ["InvalidCurrency"] = TwintFaultKind.Validation,
            ["InvalidOrder"] = TwintFaultKind.Validation,
            ["InvalidCustomerRelationKey"] = TwintFaultKind.Validation,
            ["InvalidVoucherCategory"] = TwintFaultKind.Validation,
            ["InvalidVoucher"] = TwintFaultKind.Validation,
            ["InvalidMerchantTransactionReference"] = TwintFaultKind.Validation,
            ["InvalidToken"] = TwintFaultKind.Validation,
            ["DurationTooLong"] = TwintFaultKind.Validation,
            ["InvalidPreAuthOrder"] = TwintFaultKind.Validation,
            ["InvalidShippingMethod"] = TwintFaultKind.Validation,
            ["InvalidCustomerDataScope"] = TwintFaultKind.Validation,
            ["InvalidScheduledProcessingDate"] = TwintFaultKind.Validation,
            ["InvalidCombinedOrder"] = TwintFaultKind.Validation,
            ["StatusTransitionError"] = TwintFaultKind.StatusTransition,
            ["ActiveOrderError"] = TwintFaultKind.ActiveOrder,
            ["AuthorizationError"] = TwintFaultKind.Refused,
            ["FundsError"] = TwintFaultKind.Refused,
            ["AccountLockedError"] = TwintFaultKind.Refused,
            ["TimeoutError"] = TwintFaultKind.Timeout,
            ["ReversalError"] = TwintFaultKind.Reversal,
            ["ActivePairingError"] = TwintFaultKind.Pairing,
            ["UnspecifiedPairingError"] = TwintFaultKind.Pairing,
            ["PairingError"] = TwintFaultKind.Pairing,
            ["CashregisterAccessError"] = TwintFaultKind.CashRegisterAccess,
            ["BusinessError"] = TwintFaultKind.Business,
            ["UofNotAllowed"] = TwintFaultKind.Business,
            ["InvalidOperationForCombinedOrder"] = TwintFaultKind.Business,
            ["UnauthorizedObjection"] = TwintFaultKind.Business,
            ["CertificateRenewalRefused"] = TwintFaultKind.CertificateRenewal,
            ["CertificateRenewalNotAllowed"] = TwintFaultKind.CertificateRenewal,
            ["ExpressConnectionCanceled"] = TwintFaultKind.ExpressCheckout,
            ["ExpressCheckoutCredentialsInvalid"] = TwintFaultKind.ExpressCheckout,
        };

        // Numeric codes documented in twint_fault_types_v10.xsd.
        private static readonly Dictionary<string, TwintFaultKind> ByCode = new Dictionary<string, TwintFaultKind>(StringComparer.Ordinal)
        {
            ["1000"] = TwintFaultKind.System,
            ["1110"] = TwintFaultKind.Validation,
            ["1111"] = TwintFaultKind.Validation,
            ["1112"] = TwintFaultKind.Validation,
            ["1113"] = TwintFaultKind.Validation,
            ["1114"] = TwintFaultKind.Validation,
            ["1116"] = TwintFaultKind.Validation,
            ["1117"] = TwintFaultKind.Validation,
            ["1118"] = TwintFaultKind.Validation,
            ["1119"] = TwintFaultKind.Validation,
            ["1200"] = TwintFaultKind.StatusTransition,
            ["1201"] = TwintFaultKind.ActiveOrder,
            ["1202"] = TwintFaultKind.Refused,
            ["1203"] = TwintFaultKind.Timeout,
            ["1204"] = TwintFaultKind.Reversal,
            ["1205"] = TwintFaultKind.Pairing,
            ["1207"] = TwintFaultKind.Refused,
            ["1208"] = TwintFaultKind.Pairing,
            ["1209"] = TwintFaultKind.Refused,
            ["1210"] = TwintFaultKind.CashRegisterAccess,
            ["1299"] = TwintFaultKind.Business,
            ["1300"] = TwintFaultKind.CertificateRenewal,
        };

        public static TwintFaultKind Classify(string? name, string? code, string? status)
        {
            if (name != null && ByElement.TryGetValue(name, out var kind)) return kind;
            // The official SDK identifies faults by ErrorCode/Status (for example STATUS_TRANSITION_ERROR): accept the
            // status as element name too, in UPPER_SNAKE_CASE.
            if (status != null && ByElement.TryGetValue(status.Replace("_", string.Empty), out kind)) return kind;
            if (status != null && status.StartsWith("INPUT_ERROR", StringComparison.OrdinalIgnoreCase)) return TwintFaultKind.Validation;
            if (code != null && ByCode.TryGetValue(code.Trim(), out kind)) return kind;
            return TwintFaultKind.Unknown;
        }

        public static TwintFaultException ToException(TwintFault fault) =>
            fault.Kind switch
            {
                TwintFaultKind.Validation => new TwintValidationException(fault),
                TwintFaultKind.StatusTransition => new TwintStatusTransitionException(fault),
                TwintFaultKind.Refused => new TwintPaymentRefusedException(fault),
                TwintFaultKind.Reversal => new TwintReversalException(fault),
                TwintFaultKind.Pairing => new TwintPairingException(fault),
                TwintFaultKind.ActiveOrder => new TwintPairingException(fault),
                TwintFaultKind.CertificateRenewal => new TwintCertificateRenewalException(fault),
                TwintFaultKind.System => new TwintSystemException(fault),
                TwintFaultKind.Timeout => new TwintSystemException(fault),
                _ => new TwintFaultException(fault),
            };

        public static TwintFault Parse(XElement faultElement)
        {
            string? Text(string localName) => faultElement.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

            var detail = faultElement.Elements().FirstOrDefault(e => e.Name.LocalName == "detail");
            var specific = detail?.Elements().FirstOrDefault();
            var errorCode = specific?.Descendants().FirstOrDefault(e => e.Name.LocalName == "ErrorCode");
            string? Code(string localName) => errorCode?.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

            return new TwintFault(
                specific?.Name.LocalName,
                Text("faultcode"),
                Text("faultstring"),
                Code("Code"),
                Code("Status"),
                Code("DetailCode"),
                Code("DetailDescription"));
        }
    }
}
