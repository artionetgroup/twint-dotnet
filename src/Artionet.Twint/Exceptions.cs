using System;

namespace Artionet.Twint
{
    /// <summary>Base class of all errors raised by this library.</summary>
    public class TwintException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public TwintException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// The request did not reach TWINT or the answer is not a SOAP message: network, TLS or certificate problem,
    /// HTTP error page, proxy... These errors are usually transient and can be retried for read operations.
    /// </summary>
    public class TwintTransportException : TwintException
    {
        /// <summary>Creates the exception.</summary>
        public TwintTransportException(string message, int? httpStatusCode = null, string? responseBody = null, Exception? innerException = null)
            : base(message, innerException)
        {
            HttpStatusCode = httpStatusCode;
            ResponseBody = responseBody;
        }

        /// <summary>HTTP status code, when an answer was received.</summary>
        public int? HttpStatusCode { get; }

        /// <summary>Beginning of the body of the answer (max. 2000 characters), for diagnostics.</summary>
        public string? ResponseBody { get; }
    }

    /// <summary>The answer is a SOAP message that this library cannot read (unexpected structure or value).</summary>
    public class TwintProtocolException : TwintException
    {
        /// <summary>Creates the exception.</summary>
        public TwintProtocolException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    /// <summary>Category of a TWINT fault, derived from the fault element of the WSDL.</summary>
    public enum TwintFaultKind
    {
        /// <summary>Unknown fault element.</summary>
        Unknown = 0,
        /// <summary><c>SystemError</c> (1000): technical error at TWINT, may be retried.</summary>
        System,
        /// <summary>Invalid input: <c>InvalidParameter</c>, <c>InvalidMerchant</c>, <c>InvalidAmount</c>, <c>InvalidOrder</c>...</summary>
        Validation,
        /// <summary><c>StatusTransitionError</c> (1200): the order is not in a state that allows the operation.</summary>
        StatusTransition,
        /// <summary><c>ActiveOrderError</c> (1201): another order is already active on the cash register.</summary>
        ActiveOrder,
        /// <summary><c>AuthorizationError</c> (1202), <c>FundsError</c> (1209), <c>AccountLockedError</c> (1207): the payment was refused.</summary>
        Refused,
        /// <summary><c>TimeoutError</c> (1203).</summary>
        Timeout,
        /// <summary><c>ReversalError</c> (1204): the refund was refused (amount too high, order not reversible...).</summary>
        Reversal,
        /// <summary><c>ActivePairingError</c>, <c>PairingError</c>, <c>UnspecifiedPairingError</c>.</summary>
        Pairing,
        /// <summary><c>CashregisterAccessError</c> (1210).</summary>
        CashRegisterAccess,
        /// <summary><c>CertificateRenewalRefused</c> (1300), <c>CertificateRenewalNotAllowed</c>.</summary>
        CertificateRenewal,
        /// <summary><c>ExpressConnectionCanceled</c>, <c>ExpressCheckoutCredentialsInvalid</c>.</summary>
        ExpressCheckout,
        /// <summary><c>BusinessError</c> (1299) and other business rules (User on File, combined orders...).</summary>
        Business,
    }

    /// <summary>TWINT answered with a SOAP fault.</summary>
    public class TwintFaultException : TwintException
    {
        /// <summary>Creates the exception.</summary>
        public TwintFaultException(TwintFault fault)
            : base(BuildMessage(fault))
        {
            Fault = fault ?? throw new ArgumentNullException(nameof(fault));
        }

        /// <summary>Details of the fault.</summary>
        public TwintFault Fault { get; }

        /// <summary>Category of the fault.</summary>
        public TwintFaultKind Kind => Fault.Kind;

        /// <summary>Numeric code (<c>ErrorCode/Code</c>), for example <c>1200</c>.</summary>
        public string? ErrorCode => Fault.Code;

        /// <summary>Symbolic status (<c>ErrorCode/Status</c>), for example <c>STATUS_TRANSITION_ERROR</c>.</summary>
        public string? ErrorStatus => Fault.Status;

        /// <summary>Whether retrying the same call later may succeed (system and timeout errors).</summary>
        public bool IsTransient => Fault.Kind == TwintFaultKind.System || Fault.Kind == TwintFaultKind.Timeout;

        private static string BuildMessage(TwintFault fault)
        {
            if (fault == null) return "TWINT fault.";
            var text = "TWINT fault " + (fault.Name ?? fault.FaultCode ?? "?");
            if (!string.IsNullOrEmpty(fault.Code) || !string.IsNullOrEmpty(fault.Status))
            {
                text += " [" + fault.Code + " " + fault.Status + "]";
            }

            if (!string.IsNullOrEmpty(fault.DetailDescription)) text += ": " + fault.DetailDescription;
            else if (!string.IsNullOrEmpty(fault.FaultString)) text += ": " + fault.FaultString;
            return text;
        }
    }

    /// <summary>Invalid input (<see cref="TwintFaultKind.Validation"/>).</summary>
    public sealed class TwintValidationException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintValidationException(TwintFault fault) : base(fault) { }
    }

    /// <summary>The order is not in a state that allows the operation (<see cref="TwintFaultKind.StatusTransition"/>).</summary>
    public sealed class TwintStatusTransitionException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintStatusTransitionException(TwintFault fault) : base(fault) { }
    }

    /// <summary>The payment was refused (<see cref="TwintFaultKind.Refused"/>).</summary>
    public sealed class TwintPaymentRefusedException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintPaymentRefusedException(TwintFault fault) : base(fault) { }
    }

    /// <summary>The refund was refused (<see cref="TwintFaultKind.Reversal"/>).</summary>
    public sealed class TwintReversalException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintReversalException(TwintFault fault) : base(fault) { }
    }

    /// <summary>Pairing problem (<see cref="TwintFaultKind.Pairing"/>, <see cref="TwintFaultKind.ActiveOrder"/>).</summary>
    public sealed class TwintPairingException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintPairingException(TwintFault fault) : base(fault) { }
    }

    /// <summary>Certificate renewal refused or not allowed yet (<see cref="TwintFaultKind.CertificateRenewal"/>).</summary>
    public sealed class TwintCertificateRenewalException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintCertificateRenewalException(TwintFault fault) : base(fault) { }
    }

    /// <summary>Technical error at TWINT (<see cref="TwintFaultKind.System"/>, <see cref="TwintFaultKind.Timeout"/>).</summary>
    public sealed class TwintSystemException : TwintFaultException
    {
        /// <summary>Creates the exception.</summary>
        public TwintSystemException(TwintFault fault) : base(fault) { }
    }

    /// <summary>An operation answered normally but reported a failure, for example <c>CancelCheckIn</c> with status ERROR.</summary>
    public sealed class TwintOperationFailedException : TwintException
    {
        /// <summary>Creates the exception.</summary>
        public TwintOperationFailedException(string operation, string message)
            : base(message)
        {
            Operation = operation;
        }

        /// <summary>Name of the SOAP operation.</summary>
        public string Operation { get; }
    }

    /// <summary>The polling helper gave up before a final state was reached.</summary>
    public sealed class TwintPollingTimeoutException : TwintException
    {
        /// <summary>Creates the exception.</summary>
        public TwintPollingTimeoutException(string message, object? lastResult, int attempts)
            : base(message)
        {
            LastResult = lastResult;
            Attempts = attempts;
        }

        /// <summary>Last value returned by TWINT (a <see cref="TwintOrder"/> or a <see cref="FastCheckoutState"/>), if any.</summary>
        public object? LastResult { get; }

        /// <summary>Number of calls made.</summary>
        public int Attempts { get; }
    }
}
