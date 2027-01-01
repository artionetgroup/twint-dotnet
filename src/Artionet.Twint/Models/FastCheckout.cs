using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Artionet.Twint
{
    /// <summary>A shipping option offered in the Express Checkout, with its price already computed by the shop.</summary>
    public sealed class ShippingMethod
    {
        /// <summary>Creates a shipping option.</summary>
        /// <param name="id">Id returned by TWINT when the customer picks it (<c>[A-Za-z0-9-_+]{1,128}</c>).</param>
        /// <param name="label">Label shown in the app. Characters TWINT does not accept are reduced or dropped.</param>
        /// <param name="amount">Price of the shipping, already computed (same currency as the cart).</param>
        /// <param name="description">Optional description shown in the app.</param>
        public ShippingMethod(string id, string label, Money amount, string? description = null)
        {
            TwintValidation.ShippingMethodId(id, nameof(id));
            Id = id;
            Label = TwintValidation.SanitizeLabel(label, nameof(label), required: true);
            var cleanDescription = TwintValidation.SanitizeLabel(description, nameof(description), required: false);
            Description = cleanDescription.Length == 0 ? null : cleanDescription;
            Amount = amount;
        }

        /// <summary>Id of the option.</summary>
        public string Id { get; }

        /// <summary>Label, as sent to TWINT.</summary>
        public string Label { get; }

        /// <summary>Description, as sent to TWINT.</summary>
        public string? Description { get; }

        /// <summary>Price of the shipping.</summary>
        public Money Amount { get; }
    }

    /// <summary>Parameters of <c>RequestFastCheckoutCheckIn</c> (Express Checkout).</summary>
    public sealed class FastCheckoutCheckInRequest
    {
        /// <summary>Creates a request.</summary>
        /// <param name="netAmount">Amount of the cart without shipping.</param>
        /// <param name="scopes">Customer data to request (at least one).</param>
        /// <param name="shippingMethods">Shipping options with their price (max. 20). Empty for goods that are not shipped.</param>
        public FastCheckoutCheckInRequest(Money netAmount, CustomerDataScopes scopes, IEnumerable<ShippingMethod>? shippingMethods = null)
        {
            NetAmount = netAmount;
            Scopes = scopes;
            ShippingMethods = (shippingMethods ?? Enumerable.Empty<ShippingMethod>()).ToList();
        }

        /// <summary>Amount of the cart without shipping.</summary>
        public Money NetAmount { get; }

        /// <summary>Customer data to request.</summary>
        public CustomerDataScopes Scopes { get; }

        /// <summary>Shipping options.</summary>
        public IReadOnlyList<ShippingMethod> ShippingMethods { get; }

        /// <summary>QR code (default) or hosted payment page.</summary>
        public PaymentRendering Rendering { get; set; } = PaymentRendering.QrCode;

        /// <summary>Finds a shipping option by the id TWINT returns.</summary>
        public ShippingMethod? FindShippingMethod(string? id) =>
            id == null ? null : ShippingMethods.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.Ordinal));

        /// <summary>
        /// Amount to charge with <see cref="TwintClient.StartFastCheckoutOrderAsync"/>: the net amount plus the price of the
        /// shipping option the customer chose (or the net amount alone when there is none).
        /// </summary>
        public Money TotalFor(string? shippingMethodId)
        {
            if (shippingMethodId == null) return NetAmount;
            var method = FindShippingMethod(shippingMethodId)
                ?? throw new ArgumentException("Unknown shipping method '" + shippingMethodId + "'.", nameof(shippingMethodId));
            return NetAmount + method.Amount;
        }
    }

    /// <summary>Answer of <c>RequestFastCheckoutCheckIn</c>: what to show the customer.</summary>
    public sealed class FastCheckoutCheckIn
    {
        /// <summary>Pairing UUID, to monitor the check-in and to start the order.</summary>
        public Guid PairingUuid { get; internal set; }

        /// <summary>Pairing status.</summary>
        public PairingStatus PairingStatus { get; internal set; }

        /// <summary>Token to display for manual entry (<c>Token/DisplayToken</c>); content of the QR code and of the app switch.</summary>
        public string DisplayToken { get; internal set; } = string.Empty;

        /// <summary>Token for machine-to-machine use (<c>Token/APIToken</c>).</summary>
        public string ApiToken { get; internal set; } = string.Empty;

        /// <summary>QR code image of the token (<c>Token/QRCodeImage</c>).</summary>
        public QrCodeImage? TokenQrCode { get; internal set; }

        /// <summary>QR code image requested with <see cref="PaymentRendering.QrCode"/>, when returned.</summary>
        public QrCodeImage? QrCode { get; internal set; }

        /// <summary>Hosted page, with <see cref="PaymentRendering.PaymentPage"/>.</summary>
        public Uri? TwintUrl { get; internal set; }

        /// <summary>Content to encode in a QR code drawn by the caller.</summary>
        public string QrCodePayload => DisplayToken;

        /// <summary>Best image to show: <see cref="QrCode"/>, otherwise <see cref="TokenQrCode"/>.</summary>
        public QrCodeImage? BestQrCode => QrCode ?? TokenQrCode;
    }

    /// <summary>Answer of <c>MonitorFastCheckoutCheckIn</c>.</summary>
    public sealed class FastCheckoutState
    {
        /// <summary>Pairing UUID.</summary>
        public Guid PairingUuid { get; internal set; }

        /// <summary>Pairing status: in progress (waiting), active (the customer accepted) or no pairing (cancelled or expired).</summary>
        public PairingStatus PairingStatus { get; internal set; }

        /// <summary>Shipping option chosen by the customer.</summary>
        public string? ShippingMethodId { get; internal set; }

        /// <summary>Customer data, when the customer shared it.</summary>
        public CustomerData? CustomerData { get; internal set; }

        /// <summary>The customer accepted: start the order with <see cref="TwintClient.StartFastCheckoutOrderAsync"/>.</summary>
        public bool IsPaired => PairingStatus == PairingStatus.PairingActive;

        /// <summary>Still waiting for the customer.</summary>
        public bool IsPending => PairingStatus == PairingStatus.PairingInProgress;

        /// <summary>Cancelled by the customer or expired.</summary>
        public bool IsAborted => PairingStatus == PairingStatus.NoPairing;
    }

    /// <summary>Customer data shared in an Express Checkout.</summary>
    public sealed class CustomerData
    {
        internal CustomerData(IReadOnlyDictionary<string, string> fields)
        {
            Fields = fields;
            if (fields.TryGetValue(Soap.WireValues.ScopeShippingAddress, out var address))
            {
                RawShippingAddress = address;
                ShippingAddress = TwintAddress.TryParse(address, out var parsed) ? parsed : null;
            }

            Email = fields.TryGetValue(Soap.WireValues.ScopeEmail, out var email) ? email : null;
            PhoneNumber = fields.TryGetValue(Soap.WireValues.ScopePhoneNumber, out var phone) ? phone : null;
            if (fields.TryGetValue(Soap.WireValues.ScopeDateOfBirth, out var birth))
            {
                RawDateOfBirth = birth;
                DateOfBirth = ParseDate(birth);
            }
        }

        /// <summary>All fields, by TWINT name (<c>shipping_address</c>, <c>email</c>...).</summary>
        public IReadOnlyDictionary<string, string> Fields { get; }

        /// <summary>Shipping address, when shared and readable.</summary>
        public TwintAddress? ShippingAddress { get; }

        /// <summary>Shipping address as sent by TWINT (one string, separated by <c>|</c>).</summary>
        public string? RawShippingAddress { get; }

        /// <summary>E-mail address.</summary>
        public string? Email { get; }

        /// <summary>Phone number, as sent (usually E.164, for example <c>+41791234567</c>).</summary>
        public string? PhoneNumber { get; }

        /// <summary>Date of birth (date part only), when shared and readable.</summary>
        public DateTime? DateOfBirth { get; }

        /// <summary>Date of birth as sent by TWINT (<c>dd/MM/yyyy</c>).</summary>
        public string? RawDateOfBirth { get; }

        /// <summary>Age in full years on <paramref name="today"/>, for age checks (alcohol, tobacco).</summary>
        public int? AgeOn(DateTime today)
        {
            if (DateOfBirth == null) return null;
            var birth = DateOfBirth.Value.Date;
            var age = today.Year - birth.Year;
            if (today.Date < birth.AddYears(age)) age--;
            return age;
        }

        internal static DateTime? ParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var formats = new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd.MM.yyyy" };
            return DateTime.TryParseExact(value!.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : (DateTime?)null;
        }
    }
}
