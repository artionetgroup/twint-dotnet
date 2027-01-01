using System;

namespace Artionet.Twint
{
    /// <summary>
    /// QR code image rendered by TWINT, as a data URI (RFC 2397), usually <c>data:image/png;base64,...</c>.
    /// Put <see cref="DataUri"/> in an <c>img</c> element, or write <see cref="GetBytes"/> to a file.
    /// To draw the code yourself, encode <see cref="TwintOrder.QrCodePayload"/> with the QR library of your choice.
    /// </summary>
    public sealed class QrCodeImage
    {
        private QrCodeImage(string dataUri, string mediaType, string base64)
        {
            DataUri = dataUri;
            MediaType = mediaType;
            _base64 = base64;
        }

        private readonly string _base64;

        /// <summary>The data URI as returned by TWINT.</summary>
        public string DataUri { get; }

        /// <summary>Media type, for example <c>image/png</c>.</summary>
        public string MediaType { get; }

        /// <summary>Decoded image bytes.</summary>
        public byte[] GetBytes() => Convert.FromBase64String(_base64);

        /// <summary>Reads a data URI. Throws <see cref="FormatException"/> when it is not a base64 data URI.</summary>
        public static QrCodeImage Parse(string dataUri)
        {
            if (TryParse(dataUri, out var image)) return image!;
            throw new FormatException("Not a base64 data URI.");
        }

        /// <summary>Reads a data URI.</summary>
        public static bool TryParse(string? dataUri, out QrCodeImage? image)
        {
            image = null;
            if (string.IsNullOrWhiteSpace(dataUri)) return false;
            var value = dataUri!.Trim();
            if (!value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return false;
            var comma = value.IndexOf(',');
            if (comma < 0) return false;
            var header = value.Substring(5, comma - 5);
            var payload = value.Substring(comma + 1);
            const string base64Marker = ";base64";
            if (!header.EndsWith(base64Marker, StringComparison.OrdinalIgnoreCase)) return false;
            var mediaType = header.Substring(0, header.Length - base64Marker.Length);
            try
            {
                Convert.FromBase64String(payload);
            }
            catch (FormatException)
            {
                return false;
            }

            image = new QrCodeImage(value, mediaType.Length == 0 ? "text/plain" : mediaType, payload);
            return true;
        }

        /// <inheritdoc />
        public override string ToString() => DataUri;
    }
}
