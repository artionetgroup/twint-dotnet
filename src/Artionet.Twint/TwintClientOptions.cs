using System;

namespace Artionet.Twint
{
    /// <summary>Settings of a <see cref="TwintClient"/>. Contains no secret: the certificate is passed separately.</summary>
    public sealed class TwintClientOptions
    {
        /// <summary>Environment (Test, Production or custom). Defaults to <see cref="TwintEnvironment.Test"/>.</summary>
        public TwintEnvironment Environment { get; set; } = TwintEnvironment.Test;

        /// <summary>UUID of the merchant (store), as given by TWINT. Either this or <see cref="MerchantAliasId"/>.</summary>
        public Guid? MerchantUuid { get; set; }

        /// <summary>Alias of the merchant, as an alternative to <see cref="MerchantUuid"/>.</summary>
        public string? MerchantAliasId { get; set; }

        /// <summary>
        /// Identifier of the cash register (max. 50 characters). For a web shop, one stable id per shop, for example <c>webshop-1</c>.
        /// </summary>
        public string CashRegisterId { get; set; } = "webshop";

        /// <summary>Optional service agent UUID (only when a service agent acts on behalf of the merchant).</summary>
        public Guid? ServiceAgentUuid { get; set; }

        /// <summary>Name of the calling software, sent in every request header (max. 50 characters).</summary>
        public string ClientSoftwareName { get; set; } = "Artionet.Twint";

        /// <summary>Version of the calling software, sent in every request header (max. 50 characters).</summary>
        public string ClientSoftwareVersion { get; set; } = TwintClient.LibraryVersion;

        /// <summary>
        /// Enrolls the cash register (<c>EnrollCashRegister</c>, type EPOS) once per client before the first order operation,
        /// as the official SDK does. Defaults to <c>true</c>.
        /// </summary>
        public bool AutoEnrollCashRegister { get; set; } = true;

        /// <summary>HTTP timeout of one SOAP call when the client creates its own <see cref="System.Net.Http.HttpClient"/>.</summary>
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Generator of the <c>MessageId</c> header. Defaults to <see cref="Guid.NewGuid"/>.</summary>
        public Func<Guid>? MessageIdGenerator { get; set; }

        internal void Validate()
        {
            if (Environment == null) throw new ArgumentException("Environment is required.", nameof(Environment));
            var hasUuid = MerchantUuid.HasValue && MerchantUuid.Value != Guid.Empty;
            var hasAlias = !string.IsNullOrWhiteSpace(MerchantAliasId);
            if (hasUuid == hasAlias)
            {
                throw new ArgumentException("Set exactly one of MerchantUuid or MerchantAliasId.");
            }

            CheckToken(CashRegisterId, nameof(CashRegisterId));
            CheckToken(ClientSoftwareName, nameof(ClientSoftwareName));
            CheckToken(ClientSoftwareVersion, nameof(ClientSoftwareVersion));
            if (hasAlias) CheckToken(MerchantAliasId, nameof(MerchantAliasId));
        }

        private static void CheckToken(string? value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException(name + " is required.", name);
            if (value!.Length > 50) throw new ArgumentException(name + " cannot exceed 50 characters.", name);
        }
    }
}
