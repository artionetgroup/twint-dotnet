using System;
using System.Globalization;

namespace Artionet.Twint
{
    /// <summary>
    /// An amount of money in a given ISO 4217 currency. Always backed by <see cref="decimal"/>, never by a floating point type.
    /// </summary>
    /// <remarks>
    /// <c>default(Money)</c> is CHF 0.00. Amounts are non-negative, because the TWINT API does not accept negative amounts
    /// (a refund is a separate reversal order with a positive amount).
    /// </remarks>
    public readonly struct Money : IEquatable<Money>, IComparable<Money>
    {
        /// <summary>The Swiss franc currency code.</summary>
        public const string ChfCurrency = "CHF";

        private readonly string? _currency;

        /// <summary>Creates an amount.</summary>
        /// <param name="amount">The amount, zero or positive, with at most two decimals.</param>
        /// <param name="currency">A three-letter ISO 4217 currency code, for example <c>CHF</c>.</param>
        public Money(decimal amount, string currency)
        {
            if (currency == null) throw new ArgumentNullException(nameof(currency));
            var normalized = currency.Trim().ToUpperInvariant();
            if (normalized.Length != 3 || !IsAsciiLetters(normalized))
            {
                throw new ArgumentException("The currency must be a three-letter ISO 4217 code.", nameof(currency));
            }

            if (amount < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "The amount cannot be negative.");
            }

            if (decimal.Round(amount, 2) != amount)
            {
                throw new ArgumentException("The amount cannot have more than two decimals.", nameof(amount));
            }

            Amount = amount;
            _currency = normalized;
        }

        /// <summary>The amount.</summary>
        public decimal Amount { get; }

        /// <summary>The ISO 4217 currency code.</summary>
        public string Currency => _currency ?? ChfCurrency;

        /// <summary>Creates an amount in Swiss francs.</summary>
        public static Money Chf(decimal amount) => new Money(amount, ChfCurrency);

        /// <summary>Zero Swiss francs.</summary>
        public static Money ZeroChf => Chf(0m);

        /// <summary>Whether the amount is zero.</summary>
        public bool IsZero => Amount == 0m;

        /// <summary>Adds two amounts of the same currency.</summary>
        public Money Add(Money other)
        {
            EnsureSameCurrency(other);
            return new Money(Amount + other.Amount, Currency);
        }

        /// <summary>Subtracts an amount of the same currency. The result cannot be negative.</summary>
        public Money Subtract(Money other)
        {
            EnsureSameCurrency(other);
            return new Money(Amount - other.Amount, Currency);
        }

        /// <inheritdoc cref="Add"/>
        public static Money operator +(Money left, Money right) => left.Add(right);

        /// <inheritdoc cref="Subtract"/>
        public static Money operator -(Money left, Money right) => left.Subtract(right);

        /// <summary>Equality.</summary>
        public static bool operator ==(Money left, Money right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(Money left, Money right) => !left.Equals(right);

        /// <summary>Comparison (same currency only).</summary>
        public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

        /// <summary>Comparison (same currency only).</summary>
        public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

        /// <summary>Comparison (same currency only).</summary>
        public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

        /// <summary>Comparison (same currency only).</summary>
        public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

        /// <inheritdoc />
        public bool Equals(Money other) => Amount == other.Amount && string.Equals(Currency, other.Currency, StringComparison.Ordinal);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is Money other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => unchecked((Amount.GetHashCode() * 397) ^ Currency.GetHashCode());

        /// <inheritdoc />
        public int CompareTo(Money other)
        {
            EnsureSameCurrency(other);
            return Amount.CompareTo(other.Amount);
        }

        /// <summary>Formats the amount as <c>CHF 12.50</c>.</summary>
        public override string ToString() => Currency + " " + Amount.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>The amount as written in the SOAP messages (<c>12.50</c>).</summary>
        internal string ToXmlAmount() => Amount.ToString("0.00", CultureInfo.InvariantCulture);

        internal static Money FromXml(string amount, string currency)
        {
            var value = decimal.Parse(amount.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture);
            var code = string.IsNullOrWhiteSpace(currency) ? ChfCurrency : currency.Trim().ToUpperInvariant();
            // Amounts returned by TWINT (for example a fee) may carry more than two decimals: keep them as they are.
            return new Money(value, code, skipValidation: true);
        }

        private Money(decimal amount, string currency, bool skipValidation)
        {
            _ = skipValidation;
            Amount = amount;
            _currency = currency;
        }

        private void EnsureSameCurrency(Money other)
        {
            if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Currencies must match: {Currency} and {other.Currency}.");
            }
        }

        private static bool IsAsciiLetters(string value)
        {
            foreach (var c in value)
            {
                if (c < 'A' || c > 'Z') return false;
            }

            return true;
        }
    }
}
