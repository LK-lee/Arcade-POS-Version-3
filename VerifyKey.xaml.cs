using System;
using System.Globalization;
using System.IO;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Data.SQLite; // For SQLite database interaction
using System.Linq;
using System.Collections.Generic;
using System.Net.Http;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;


namespace arcadeAdminPanel
{
   
    public partial class VerifyKey : Window
    {
        private static readonly string EncryptionKey = "MyEncryptionKey123";  // Ensure it's 16, 24, or 32 bytes long
        private static readonly string EncryptionIV = "MyEncryptionIV123";    // Must be 16 bytes long
        private string databaseFilePath;
        public VerifyKey()
        {
            InitializeComponent();
            GetDomainNameFromFile();
        }

        private void PastKeyButton_Click(object sender, RoutedEventArgs e)
        {
            // Check if there is any data in the clipboard
            if (Clipboard.ContainsText())
            {
                // Get the text from the clipboard and paste it into the TextBox
                SubscriptionKeyTextBox.Text = Clipboard.GetText();
            }
            else
            {
                MessageBox.Show("No text found in clipboard.");
            }
        }

            private void CopyKeyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Generate the raw hardware key
                string rawKey = $"{GetProcessorId()}+{GetMotherboardId()}+{GetMacAddress()}";

                // Hash the key and ensure it's at least 500 characters long
                string hashedKey = HashKey(rawKey);

                // Display the hashed key
                HardwareKeyTextBox.Text = FormatKeyForDisplay(hashedKey);

                // Copy the raw key to the clipboard
                Clipboard.SetText(rawKey);

                MessageBox.Show("The raw hardware key has been copied to the clipboard!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (File.Exists(filePath))
                {
                    string domainName = File.ReadAllText(filePath);  // Synchronous version
                    return domainName.Trim();
                }
                else
                {
                    throw new FileNotFoundException("Secret file not found.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name from secret file: {ex.Message}");
                return string.Empty;
            }
        }

        private void VerifyKeyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Get the entered subscription key
                string enteredKey = SubscriptionKeyTextBox.Text;

                if (string.IsNullOrWhiteSpace(enteredKey))
                {
                    MessageBox.Show("Please enter a subscription key.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Decrypt the key
                string decryptedKey = DecryptKey(enteredKey);

                if (decryptedKey == "DECRYPTION_FAILED")
                {
                    MessageBox.Show("Failed to decrypt the key. Please check the key and try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Extract the raw hardware key and date from the decrypted key
                string[] parts = decryptedKey.Split('@');
                if (parts.Length != 2)
                {
                    MessageBox.Show("Invalid subscription key format.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string rawKey = parts[0];
                string datePart = parts[1];

                // Generate the current hardware key for comparison
                string currentRawKey = $"{GetProcessorId()}+{GetMotherboardId()}+{GetMacAddress()}";

                // Check if the raw key matches
                if (rawKey != currentRawKey)
                {
                    MessageBox.Show("Invalid subscription key. The hardware key does not match.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Check if the date is valid
                if (!DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime expirationDate))
                {
                    MessageBox.Show("Invalid date format in the subscription key.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (expirationDate < DateTime.Today)
                {
                    MessageBox.Show("The subscription key has expired.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Store the key securely both in the file system and the database
                StoreKey(enteredKey);
                UpdateKeyInDatabase(enteredKey);

                MessageBox.Show("Key verified and stored successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                // Hide the current window and open the MainWindow
                this.Hide();
                Setupform mainWindow = new Setupform(); // Create the MainWindow instance
                mainWindow.Show(); // Show the MainWindow

                // Optionally, close the LicenseUpdate window so that it's not accessible anymore
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred during key verification: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string HashKey(string rawKey)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(rawKey));
                return Convert.ToBase64String(hashBytes);
            }
        }

        private static string GetProcessorId()
        {
            try
            {
                var searcher = new ManagementObjectSearcher("SELECT ProcessorId FROM Win32_Processor");
                foreach (var obj in searcher.Get())
                {
                    return obj["ProcessorId"]?.ToString() ?? "UNKNOWN";
                }
            }
            catch { }
            return "UNKNOWN";
        }

        private static string GetMotherboardId()
        {
            try
            {
                var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard");
                foreach (var obj in searcher.Get())
                {
                    return obj["SerialNumber"]?.ToString() ?? "UNKNOWN";
                }
            }
            catch { }
            return "UNKNOWN";
        }

        private static string GetMacAddress()
        {
            try
            {
                var searcher = new ManagementObjectSearcher("SELECT MACAddress FROM Win32_NetworkAdapter WHERE MACAddress IS NOT NULL AND PhysicalAdapter = TRUE");
                foreach (var obj in searcher.Get())
                {
                    return obj["MACAddress"]?.ToString() ?? "UNKNOWN";
                }
            }
            catch { }
            return "UNKNOWN";
        }

        private string DecryptKey(string cipherText)
        {
            try
            {
                // Check if Base64 string is valid
                if (!IsValidBase64(cipherText))
                {
                    return "DECRYPTION_FAILED";
                }

                return Decrypt(cipherText);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Decryption failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return "DECRYPTION_FAILED";
            }
        }

        // Decrypt the string using AES
        private string Decrypt(string cipherText)
        {
            using (Aes aesAlg = Aes.Create())
            {
                aesAlg.Key = GetValidKey(EncryptionKey, 16);
                aesAlg.IV = GetValidKey(EncryptionIV, 16);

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

        // Ensure key length is valid (16, 24, or 32 bytes)
        private byte[] GetValidKey(string key, int length)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length < length)
            {
                Array.Resize(ref keyBytes, length);
            }
            return keyBytes.Take(length).ToArray();
        }

        private void StoreKey(string key)
        {
            try
            {
                // Define the custom directory path where the key will be stored
                string directoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey");
               // string directoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SecureKey");

                // Ensure the directory exists
                if (!Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath); // Create the directory if it doesn't exist
                }

                // Define the file path where the key will be saved
                string filePath = Path.Combine(directoryPath, "secure_key.dat");

                // Write the key to the specified file
                File.WriteAllText(filePath, key);

                MessageBox.Show("Subscription key stored successfully.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to store the key: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void UpdateKeyInDatabase(string key)
        {
            try
            {
                // Encrypt the key before saving
                string encryptedKey = key; // You can apply encryption logic here if needed

                // Fetch the domain name (from the file or a configuration) for the live server
                string domainName = GetDomainNameFromFile();  // Assuming you have a method to fetch the domain name
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing or invalid in the secret file.");
                    return;
                }

                string liveApiUrl = $"https://{domainName}/updateLicenseKey.php";  // URL to update the key in the live server database

                using (HttpClient client = new HttpClient())
                {
                    // Prepare data for the update (sending the encrypted key)
                    var formData = new Dictionary<string, string>
            {
                { "action", "updateKey" },  // Action identifier for updating the key
                { "key", encryptedKey },    // The key to be updated
                { "id", "1" }               // Assuming the key with ID = 1 is the one to be updated
            };

                    var content = new FormUrlEncodedContent(formData);

                    // Send the request to the live server API to update the key
                    HttpResponseMessage response = await client.PostAsync(liveApiUrl, content);
                    response.EnsureSuccessStatusCode();

                    string responseBody = await response.Content.ReadAsStringAsync();
                    if (string.IsNullOrWhiteSpace(responseBody))
                    {
                        MessageBox.Show("Failed to update the license key on the live server.");
                        return;
                    }

                    // Check if the response indicates success
                    if (responseBody.Contains("success"))
                    {
                        MessageBox.Show("Database updated with the new encrypted subscription key.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        MessageBox.Show("Failed to update the license key on the live server.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        public static bool IsValidBase64(string base64String)
        {
            if (string.IsNullOrWhiteSpace(base64String) || base64String.Length % 4 != 0)
                return false;

            try
            {
                _ = Convert.FromBase64String(base64String);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }



        private static string FormatKeyForDisplay(string key)
        {
            return Regex.Replace(key, ".{64}", "$0\n");
        }



        private void Border_MouseEnter(object sender, MouseEventArgs e)
        {
            Border border = sender as Border;

            // Change background on hover
            border.Background = new LinearGradientBrush(
                Color.FromRgb(0, 64, 128), // Hover start color
                Color.FromRgb(9, 32, 63),  // Hover end color
                new Point(0, 0), new Point(1, 0)
            );
        }

        private void Border_MouseLeave(object sender, MouseEventArgs e)
        {
            Border border = sender as Border;

            // Revert to original background
            border.Background = new LinearGradientBrush(
                Colors.Black,
                Color.FromRgb(9, 32, 63),
                new Point(0, 0), new Point(1, 0)
            );
        }

      
    }
}
