using System;

namespace Artionet.Twint
{
    /// <summary>
    /// Shipping address of an Express Checkout. TWINT sends it as one string:
    /// <c>first name|last name|street|postal code|city|country</c>, for example
    /// <c>John|Doe|Rue de l'Écuyer 23A|8004|Zürich|CH</c>.
    /// </summary>
    public sealed class TwintAddress : IEquatable<TwintAddress>
    {
        private const char Separator = '|';

        /// <summary>Creates an address.</summary>
        public TwintAddress(string firstName, string lastName, string street, string postalCode, string city, string countryCode)
        {
            FirstName = firstName ?? string.Empty;
            LastName = lastName ?? string.Empty;
            Street = street ?? string.Empty;
            PostalCode = postalCode ?? string.Empty;
            City = city ?? string.Empty;
            CountryCode = (countryCode ?? string.Empty).ToUpperInvariant();
        }

        /// <summary>First name (may be empty).</summary>
        public string FirstName { get; }

        /// <summary>Last name.</summary>
        public string LastName { get; }

        /// <summary>Street and house number, as one line.</summary>
        public string Street { get; }

        /// <summary>Postal code (NPA/PLZ), kept as text: foreign codes may contain letters or spaces.</summary>
        public string PostalCode { get; }

        /// <summary>City.</summary>
        public string City { get; }

        /// <summary>ISO 3166-1 alpha-2 country code, upper case (<c>CH</c>, <c>LI</c>...).</summary>
        public string CountryCode { get; }

        /// <summary>First and last name.</summary>
        public string FullName => (FirstName + " " + LastName).Trim();

        /// <summary>Parses the string sent by TWINT. Throws <see cref="FormatException"/> when it cannot be read.</summary>
        public static TwintAddress Parse(string value)
        {
            if (TryParse(value, out var address)) return address!;
            throw new FormatException("Cannot read the TWINT address '" + value + "'.");
        }

        /// <summary>
        /// Parses the string sent by TWINT. Rules: exactly six fields separated by <c>|</c>, trimmed; last name, street,
        /// postal code and city are required; the country must be two letters. When there are more than six fields, the
        /// extra separators are considered part of the street (the only free-text field), so that no data is lost.
        /// </summary>
        public static bool TryParse(string? value, out TwintAddress? address)
        {
            address = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            var parts = value!.Trim().Split(Separator);
            if (parts.Length < 6) return false;

            var last = parts.Length - 1;
            var firstName = parts[0].Trim();
            var lastName = parts[1].Trim();
            var street = string.Join(Separator.ToString(), parts, 2, parts.Length - 5).Trim();
            var postalCode = parts[last - 2].Trim();
            var city = parts[last - 1].Trim();
            var country = parts[last].Trim();

            if (lastName.Length == 0 || street.Length == 0 || postalCode.Length == 0 || city.Length == 0) return false;
            if (country.Length != 2 || !char.IsLetter(country[0]) || !char.IsLetter(country[1])) return false;

            address = new TwintAddress(firstName, lastName, street, postalCode, city, country);
            return true;
        }

        /// <summary>The address in the TWINT format.</summary>
        public string ToTwintString() => string.Join(Separator.ToString(), FirstName, LastName, Street, PostalCode, City, CountryCode);

        /// <summary>One line: <c>John Doe, Rue de l'Écuyer 23A, 8004 Zürich, CH</c>.</summary>
        public override string ToString() => $"{FullName}, {Street}, {PostalCode} {City}, {CountryCode}";

        /// <inheritdoc />
        public bool Equals(TwintAddress? other) =>
            other != null
            && FirstName == other.FirstName && LastName == other.LastName && Street == other.Street
            && PostalCode == other.PostalCode && City == other.City && CountryCode == other.CountryCode;

        /// <inheritdoc />
        public override bool Equals(object? obj) => Equals(obj as TwintAddress);

        /// <inheritdoc />
        public override int GetHashCode() => ToTwintString().GetHashCode();
    }
}
