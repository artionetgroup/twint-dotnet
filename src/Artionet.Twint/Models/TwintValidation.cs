using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Artionet.Twint
{
    /// <summary>Input checks that mirror the restrictions of the XSD, so that errors are found before calling TWINT.</summary>
    internal static class TwintValidation
    {
        private static readonly Regex ShippingMethodIdPattern = new Regex("^[A-Za-z0-9\\-_+]{1,128}$", RegexOptions.CultureInvariant);

        public static void MerchantReference(string? value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("The merchant transaction reference is required.", name);
            if (value!.Trim().Length > 50) throw new ArgumentException("The merchant transaction reference cannot exceed 50 characters.", name);
        }

        public static void OptionalUrl(string? value, string name)
        {
            if (value == null) return;
            if (value.Length > 250) throw new ArgumentException(name + " cannot exceed 250 characters.", name);
            if (!Uri.TryCreate(value, UriKind.Absolute, out _)) throw new ArgumentException(name + " must be an absolute URL.", name);
        }

        public static void ShippingMethodId(string? value, string name)
        {
            if (value == null || !ShippingMethodIdPattern.IsMatch(value))
            {
                throw new ArgumentException("The shipping method id must match [A-Za-z0-9-_+]{1,128}.", name);
            }
        }

        /// <summary>
        /// Keeps only what <c>RestrictedLabel256Type</c> accepts: Basic Latin, Latin-1 Supplement, punctuation, math and
        /// currency symbols. Other letters are reduced to their base letter when possible (ł stays out, ő becomes o),
        /// the rest (emojis...) is dropped.
        /// </summary>
        public static string SanitizeLabel(string? value, string name, bool required)
        {
            if (value == null)
            {
                if (required) throw new ArgumentException(name + " is required.", name);
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            var composed = value.Normalize(NormalizationForm.FormC);
            for (var i = 0; i < composed.Length; i++)
            {
                var c = composed[i];
                if (char.IsSurrogate(c)) continue;
                if (IsAllowedLabelChar(c))
                {
                    builder.Append(char.IsControl(c) ? ' ' : c);
                    continue;
                }

                foreach (var d in c.ToString().Normalize(NormalizationForm.FormD))
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark && IsAllowedLabelChar(d)) builder.Append(d);
                }
            }

            var result = Regex.Replace(builder.ToString(), "\\s+", " ").Trim();
            if (required && result.Length == 0) throw new ArgumentException(name + " is empty once reduced to the characters TWINT accepts.", name);
            if (result.Length > 256) throw new ArgumentException(name + " cannot exceed 256 characters.", name);
            return result;
        }

        internal static bool IsAllowedLabelChar(char c)
        {
            if (c <= 'ÿ') return true;
            switch (CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.ConnectorPunctuation:
                case UnicodeCategory.DashPunctuation:
                case UnicodeCategory.OpenPunctuation:
                case UnicodeCategory.ClosePunctuation:
                case UnicodeCategory.InitialQuotePunctuation:
                case UnicodeCategory.FinalQuotePunctuation:
                case UnicodeCategory.OtherPunctuation:
                case UnicodeCategory.MathSymbol:
                case UnicodeCategory.CurrencySymbol:
                    return true;
                default:
                    return false;
            }
        }
    }
}
