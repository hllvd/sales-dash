using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace SalesApp.Services
{
    public interface ICustomerDataProtector
    {
        string? Protect(string? plainText);
        string? Unprotect(string? protectedText);
    }

    /// <summary>
    /// Encrypts/decrypts sensitive customer fields (CPF/CNPJ, e-mail, phone).
    /// Prefers AES-256-GCM via CUSTOMER_ENCRYPTION_KEY / SCRAPER_ENCRYPTION_KEY (64-char hex),
    /// falling back to ASP.NET DataProtection when no hex key is configured.
    /// </summary>
    public class CustomerDataProtector : ICustomerDataProtector
    {
        private const string AesPrefix = "v1:";
        private const string DpPrefix = "dp:";
        private const int KeyHexLength = 64;
        private const int IvLength = 12;
        private const int TagLength = 16;

        private readonly byte[]? _aesKey;
        private readonly IDataProtector _dataProtector;

        public CustomerDataProtector(IConfiguration configuration, IDataProtectionProvider dataProtectionProvider)
        {
            var rawHex = configuration["CUSTOMER_ENCRYPTION_KEY"]
                ?? Environment.GetEnvironmentVariable("CUSTOMER_ENCRYPTION_KEY")
                ?? configuration["SCRAPER_ENCRYPTION_KEY"]
                ?? Environment.GetEnvironmentVariable("SCRAPER_ENCRYPTION_KEY");

            if (!string.IsNullOrWhiteSpace(rawHex) && rawHex.Trim().Length == KeyHexLength)
            {
                _aesKey = Convert.FromHexString(rawHex.Trim());
            }

            _dataProtector = dataProtectionProvider.CreateProtector("SalesApp.CustomerData.v1");
        }

        public string? Protect(string? plainText)
        {
            if (string.IsNullOrWhiteSpace(plainText))
                return null;

            var trimmed = plainText.Trim();
            if (_aesKey == null)
                return DpPrefix + _dataProtector.Protect(trimmed);

            var iv = new byte[IvLength];
            RandomNumberGenerator.Fill(iv);

            var plainBytes = Encoding.UTF8.GetBytes(trimmed);
            var cipherBytes = new byte[plainBytes.Length];
            var tag = new byte[TagLength];

            using var aesGcm = new AesGcm(_aesKey, TagLength);
            aesGcm.Encrypt(iv, plainBytes, cipherBytes, tag);

            return $"{AesPrefix}{Convert.ToBase64String(iv)}:{Convert.ToBase64String(tag)}:{Convert.ToBase64String(cipherBytes)}";
        }

        public string? Unprotect(string? protectedText)
        {
            if (string.IsNullOrWhiteSpace(protectedText))
                return null;

            try
            {
                if (protectedText.StartsWith(AesPrefix, StringComparison.Ordinal))
                {
                    if (_aesKey == null) return null;
                    var parts = protectedText[AesPrefix.Length..].Split(':');
                    if (parts.Length != 3) return null;

                    var iv = Convert.FromBase64String(parts[0]);
                    var tag = Convert.FromBase64String(parts[1]);
                    var cipherBytes = Convert.FromBase64String(parts[2]);
                    var plainBytes = new byte[cipherBytes.Length];

                    using var aesGcm = new AesGcm(_aesKey, TagLength);
                    aesGcm.Decrypt(iv, cipherBytes, tag, plainBytes);
                    return Encoding.UTF8.GetString(plainBytes);
                }

                if (protectedText.StartsWith(DpPrefix, StringComparison.Ordinal))
                {
                    return _dataProtector.Unprotect(protectedText[DpPrefix.Length..]);
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        public static string? FormatPhoneWithDdd(string? ddd, string? phone)
        {
            var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
            if (cleanPhone == null) return null;

            var cleanDdd = string.IsNullOrWhiteSpace(ddd) ? null : ddd.Trim();
            return cleanDdd == null ? cleanPhone : $"({cleanDdd}) {cleanPhone}";
        }
    }
}
