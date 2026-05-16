using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace arcadeAdminPanel
{
    public static class LicenseManager
    {
        private static readonly string EncryptionKey = "MyEncryptionKey123";  // 16, 24, or 32 bytes long
        private static readonly string EncryptionIV = "MyEncryptionIV123";    // 16 bytes long
        private static readonly string LicenseFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secure_key.dat");
        


        public static bool IsLicenseValid()
        {
            if (!File.Exists(LicenseFilePath))
                return false;

            try
            {
                string encryptedKey = File.ReadAllText(LicenseFilePath);
                string decryptedKey = DecryptLicenseKey(encryptedKey);

                if (decryptedKey == "DECRYPTION_FAILED")
                    return false;

                string[] parts = decryptedKey.Split('@');
                if (parts.Length != 2)
                    return false;

                string storedRawKey = parts[0];
                string datePart = parts[1];

                if (storedRawKey != $"{GetProcessorId()}+{GetMotherboardId()}+{GetMacAddress()}")
                    return false;

                if (!DateTime.TryParseExact(datePart, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out DateTime expirationDate) || expirationDate < DateTime.Today)
                    return false;

                return true;
            }
            catch (Exception ex)
            {
                // Log the exception details for debugging purposes
                Console.WriteLine($"Error during license validation: {ex.Message}");
                return false;
            }
        }

        public static string DecryptLicenseKey(string fileEncryptedKey)
        {
            return DecryptKey(fileEncryptedKey);
        }

        private static string DecryptKey(string cipherText)
        {
            try
            {
                if (!IsValidBase64(cipherText))
                    return "DECRYPTION_FAILED";

                return Decrypt(cipherText);
            }
            catch (FormatException)
            {
                return "DECRYPTION_FAILED"; // Handle invalid base64 format
            }
            catch (CryptographicException)
            {
                return "DECRYPTION_FAILED"; // Handle decryption-specific errors
            }
        }

        private static string Decrypt(string cipherText)
        {
            using (Aes aesAlg = Aes.Create())
            {
                aesAlg.Key = GetValidKey(EncryptionKey, 16); // Use 16-byte key
                aesAlg.IV = GetValidKey(EncryptionIV, 16);   // Use 16-byte IV

                ICryptoTransform decryptor = aesAlg.CreateDecryptor(aesAlg.Key, aesAlg.IV);
                using (MemoryStream msDecrypt = new MemoryStream(Convert.FromBase64String(cipherText)))
                {
                    using (CryptoStream csDecrypt = new CryptoStream(msDecrypt, decryptor, CryptoStreamMode.Read))
                    {
                        using (StreamReader srDecrypt = new StreamReader(csDecrypt))
                        {
                            return srDecrypt.ReadToEnd();
                        }
                    }
                }
            }
        }

        private static byte[] GetValidKey(string key, int length)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length < length)
            {
                Array.Resize(ref keyBytes, length);
            }
            return keyBytes.Take(length).ToArray();
        }

        private static bool IsValidBase64(string base64)
        {
            return !string.IsNullOrEmpty(base64) && (base64.Length % 4 == 0) && Regex.IsMatch(base64, @"^[a-zA-Z0-9\+/]*={0,2}$");
        }

        // Helper methods to get hardware details
        public static string GetProcessorId()
        {
            var searcher = new ManagementObjectSearcher("select ProcessorId from Win32_Processor");
            foreach (var obj in searcher.Get())
            {
                return obj["ProcessorId"]?.ToString() ?? "UNKNOWN";
            }
            return "UNKNOWN";
        }

        public static string GetMotherboardId()
        {
            var searcher = new ManagementObjectSearcher("select SerialNumber from Win32_BaseBoard");
            foreach (var obj in searcher.Get())
            {
                return obj["SerialNumber"]?.ToString() ?? "UNKNOWN";
            }
            return "UNKNOWN";
        }

        public static string GetMacAddress()
        {
            var searcher = new ManagementObjectSearcher("select MACAddress from Win32_NetworkAdapter where MACAddress IS NOT NULL");
            foreach (var obj in searcher.Get())
            {
                var macAddress = obj["MACAddress"]?.ToString();
                if (!string.IsNullOrEmpty(macAddress))
                {
                    return macAddress;
                }
            }
            return "UNKNOWN";
        }
    }
}
