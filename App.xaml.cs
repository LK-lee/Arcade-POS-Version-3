using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace arcadeAdminPanel
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            try
            {
                // Global exception handling
                this.DispatcherUnhandledException += App_DispatcherUnhandledException;

                // Check for license validity
                bool isLicenseValid = IsLicenseValid();

                // Check for domain file validity
                bool isDomainFileValid = !string.IsNullOrEmpty(GetDomainNameFromFile());

                if (isLicenseValid && isDomainFileValid)
                {
                    Login loginWindow = new Login();
                    loginWindow.Show();
                }
                else if (isLicenseValid && !isDomainFileValid)
                {
                    Setupform superAdminWindow = new Setupform();
                    superAdminWindow.Show();
                }
                else
                {
                    Subscription subscriptionWindow = new Subscription();
                    subscriptionWindow.Show();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.ToString(),
                    "Startup Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show(
                e.Exception.ToString(),
                "Unhandled Exception",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );

            e.Handled = true;
        }

        private bool IsLicenseValid()
        {
            try
            {
                string secureKeyPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Arcard",
                    "SecureKey",
                    "secure_key.dat"
                );

                if (!File.Exists(secureKeyPath))
                {
                    MessageBox.Show("Secure key file not found.");
                    return false;
                }

                string fileEncryptedKey = File.ReadAllText(secureKeyPath);

                // Decrypt the secure key
                string decryptedKey = LicenseManager.DecryptLicenseKey(fileEncryptedKey);

                string[] keyParts = decryptedKey.Split('@');

                if (keyParts.Length != 2)
                {
                    MessageBox.Show("Invalid decrypted key format.");
                    return false;
                }

                // Validate hardware ID
                string hardwareId = keyParts[0];

                string expectedHardwareId =
                    $"{LicenseManager.GetProcessorId()}+" +
                    $"{LicenseManager.GetMotherboardId()}+" +
                    $"{LicenseManager.GetMacAddress()}";

                if (hardwareId != expectedHardwareId)
                {
                    MessageBox.Show("Hardware ID mismatch.");
                    return false;
                }

                // Validate expiration date
                string expirationDateStr = keyParts[1];

                if (DateTime.TryParse(expirationDateStr, out DateTime expirationDate))
                {
                    if (DateTime.Now > expirationDate)
                    {
                        MessageBox.Show("License expired.");
                        return false;
                    }
                }
                else
                {
                    MessageBox.Show("Invalid expiration date.");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Error checking license:\n\n" + ex.ToString(),
                    "License Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );

                return false;
            }
        }

        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard",
                "SecureKey",
                "secret.txt"
            );

            try
            {
                if (File.Exists(filePath))
                {
                    string domainName = File.ReadAllText(filePath);
                    return domainName.Trim();
                }
                else
                {
                    MessageBox.Show("Domain file not found.");
                    return string.Empty;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Error reading domain name:\n\n{ex}",
                    "Domain File Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );

                return string.Empty;
            }
        }
    }
}