using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;

namespace arcadeAdminPanel
{
    public partial class Settings : Window
    {
        // ── File paths ──────────────────────────────────────────────────────────
        private readonly string _secretFilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "Arcard", "SecureKey", "secret.txt");

        private readonly string _secretPortFilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "Arcard", "SecureKey", "secretPort.txt");

     
        private string Username;
        private string Role;

        public Settings(string username, string role)
        {
            InitializeComponent();
            Username = username;
            Role = role;

            Login_userText.Text = $"{GetGreeting()},  {username}";

            EnsureDirectoryExists();
            LoadImage();
            LoadDomainFromFile();
            LoadSavedPortSettings();
            LoadInstalledPrinters();

            _ = LoadSettingsFromApiAsync();
        }

        // ════════════════════════════════════════════════════════════════════════
        //  HTTP CLIENT — SSL bypass (handles self-signed / internal certs)
        // ════════════════════════════════════════════════════════════════════════

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback =
                    (HttpRequestMessage msg, X509Certificate2 cert,
                     X509Chain chain, SslPolicyErrors errors) => true
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        }

        // ════════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        private void EnsureDirectoryExists()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }

        private void LoadImage()
        {
            string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
            LogoImage.Source = File.Exists(logoPath)
                ? new BitmapImage(new Uri(logoPath))
                : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
        }

        private string GetDomainName()
        {
            try { if (File.Exists(_secretFilePath)) return File.ReadAllText(_secretFilePath).Trim(); }
            catch { }
            return string.Empty;
        }

      

        // ════════════════════════════════════════════════════════════════════════
        //  DOMAIN
        // ════════════════════════════════════════════════════════════════════════

        private void LoadDomainFromFile()
        {
            if (File.Exists(_secretFilePath))
            {
                NameInput.Text = File.ReadAllText(_secretFilePath).Trim();
                NameInput.IsReadOnly = true;
                SaveButton.IsEnabled = false;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string name = NameInput.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show("Please enter a valid domain name.", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            File.WriteAllText(_secretFilePath, name);
            MessageBox.Show("Domain saved successfully!", "Success",
                MessageBoxButton.OK, MessageBoxImage.Information);
            NameInput.IsReadOnly = true;
            SaveButton.IsEnabled = false;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  SERIAL PORT
        // ════════════════════════════════════════════════════════════════════════

        private void RefreshPorts()
        {
            // ItemsSource with strings works fine — the dark ComboBox template renders them properly
            cmbPorts.ItemsSource = SerialPort.GetPortNames();
            if (cmbPorts.Items.Count == 0)
                cmbPorts.ItemsSource = new[] { "No ports found" };
        }

        private void BtnRefreshPorts_Click(object sender, RoutedEventArgs e) => RefreshPorts();

        private void cmbPorts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            btnConfirm.IsEnabled = cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null;
        }

        private void LoadSavedPortSettings()
        {
            RefreshPorts();
            if (!File.Exists(_secretPortFilePath)) return;
            try
            {
                string[] parts = File.ReadAllText(_secretPortFilePath).Split(',');
                if (parts.Length != 2) return;

                // cmbPorts uses string ItemsSource
                cmbPorts.SelectedItem = cmbPorts.Items.Cast<string>()
                                                 .FirstOrDefault(p => p == parts[0].Trim());

                // cmbBaudRate uses ComboBoxItem in XAML
                foreach (ComboBoxItem item in cmbBaudRate.Items)
                {
                    if (item.Content?.ToString() == parts[1].Trim())
                    { cmbBaudRate.SelectedItem = item; break; }
                }

                btnConfirm.IsEnabled = cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading port settings: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (cmbPorts.SelectedItem == null || cmbBaudRate.SelectedItem == null) return;

            string port = cmbPorts.SelectedItem.ToString();
            string baudRate = (cmbBaudRate.SelectedItem as ComboBoxItem)?.Content?.ToString();
            if (baudRate == null) return;

            try
            {
                string dir = Path.GetDirectoryName(_secretPortFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(_secretPortFilePath, $"{port},{baudRate}");
                MessageBox.Show("Port settings saved successfully!", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                LoadSavedPortSettings();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving port settings: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        //  PRINTER
        // ════════════════════════════════════════════════════════════════════════

        private void LoadInstalledPrinters()
        {
            cmbPrinterName.Items.Clear();

            var printers = PrinterManager.GetInstalledPrinters();
            foreach (string p in printers)
                cmbPrinterName.Items.Add(new ComboBoxItem { Content = p });

            if (cmbPrinterName.Items.Count == 0)
                cmbPrinterName.Items.Add(new ComboBoxItem { Content = "No printers found" });

            // Pre-select from saved local config
            PrinterConfig cfg = PrinterManager.LoadPrinterConfig();
            if (!string.IsNullOrEmpty(cfg.PrinterName))
            {
                foreach (ComboBoxItem item in cmbPrinterName.Items)
                {
                    if (item.Content?.ToString() == cfg.PrinterName)
                    { cmbPrinterName.SelectedItem = item; break; }
                }
            }

            if (cmbPrinterName.SelectedIndex < 0 && cmbPrinterName.Items.Count > 0)
                cmbPrinterName.SelectedIndex = 0;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  GET SETTINGS FROM API
        // ════════════════════════════════════════════════════════════════════════

        private async Task LoadSettingsFromApiAsync()
        {
            string domain = GetDomainName();
            if (string.IsNullOrEmpty(domain)) return;

            try
            {
                using (var client = CreateHttpClient())
                {
                    var content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "action", "getSettings" },
                        { "userId", SessionManager.UserId.ToString() },
                        { "token",  SessionManager.Token }
                    });

                    var httpResp = await client.PostAsync($"https://{domain}/index.php", content);
                    string json = await httpResp.Content.ReadAsStringAsync();

                    if (!httpResp.IsSuccessStatusCode)
                    {
                        // Don't block the UI for a load failure — just log to debug output
                        System.Diagnostics.Debug.WriteLine(
                            $"[Settings] getSettings failed {(int)httpResp.StatusCode}: {json}");
                        return;
                    }

                    var resp = JsonConvert.DeserializeObject<SettingsApiResponse>(json);
                    if (resp?.Status == "success" && resp.Data != null)
                        Dispatcher.Invoke(() => PopulateSettingsForm(resp.Data));
                    else
                        System.Diagnostics.Debug.WriteLine(
                            $"[Settings] getSettings API error: {resp?.Message}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Settings] getSettings exception: {ex.Message}");
            }
        }

        private void PopulateSettingsForm(SettingsData d)
        {
            txtBusinessName.Text = d.BusinessName ?? "";
            txtPhone.Text = d.Phone ?? "";
            txtEmail.Text = d.Email ?? "";
            txtAddress.Text = d.Address ?? "";
            txtGst.Text = d.GstNo ?? "";
            txtCurrency.Text = string.IsNullOrEmpty(d.Currency) ? "₹" : d.Currency;
            txtReceiptFooter.Text = d.ReceiptFooter ?? "";
            chkAllowCash.IsChecked = d.AllowCash == 1;
            chkAllowOnline.IsChecked = d.AllowOnline == 1;

            // Printer type
            foreach (ComboBoxItem item in cmbPrinterType.Items)
            {
                if (string.Equals(item.Content?.ToString(), d.PrinterType,
                                  StringComparison.OrdinalIgnoreCase))
                { cmbPrinterType.SelectedItem = item; break; }
            }

            // Paper size
            foreach (ComboBoxItem item in cmbPaperSize.Items)
            {
                if (string.Equals(item.Content?.ToString(), d.PaperSize,
                                  StringComparison.OrdinalIgnoreCase))
                { cmbPaperSize.SelectedItem = item; break; }
            }

            // Printer name — match by saved local config first, then API printer_type hint
            PrinterConfig localCfg = PrinterManager.LoadPrinterConfig();
            bool nameMatched = false;
            if (!string.IsNullOrEmpty(localCfg.PrinterName))
            {
                foreach (ComboBoxItem item in cmbPrinterName.Items)
                {
                    if (string.Equals(item.Content?.ToString(), localCfg.PrinterName,
                                      StringComparison.OrdinalIgnoreCase))
                    { cmbPrinterName.SelectedItem = item; nameMatched = true; break; }
                }
            }
            // Fallback: match printer name that contains the API printer_type string
            if (!nameMatched && !string.IsNullOrEmpty(d.PrinterType))
            {
                foreach (ComboBoxItem item in cmbPrinterName.Items)
                {
                    if (item.Content?.ToString()
                            ?.IndexOf(d.PrinterType, StringComparison.OrdinalIgnoreCase) >= 0)
                    { cmbPrinterName.SelectedItem = item; break; }
                }
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        //  SAVE BUTTONS
        // ════════════════════════════════════════════════════════════════════════

        private async void SaveBusinessInfo_Click(object sender, RoutedEventArgs e)
            => await UpdateSettingsAsync(savingPrinter: false);

        private async void SavePrinterSettings_Click(object sender, RoutedEventArgs e)
        {
            string printerName = (cmbPrinterName.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            string printerType = (cmbPrinterType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "thermal";
            string paperSize = (cmbPaperSize.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "80mm";

            PrinterManager.SavePrinterConfig(printerName, printerType, paperSize);
            await UpdateSettingsAsync(savingPrinter: true);
        }

        // ════════════════════════════════════════════════════════════════════════
        //  UPDATE SETTINGS API
        // ════════════════════════════════════════════════════════════════════════

        private async Task UpdateSettingsAsync(bool savingPrinter)
        {
            string domain = GetDomainName();
            if (string.IsNullOrEmpty(domain))
            {
                MessageBox.Show("Domain name is missing. Please save it first.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            string printerName = (cmbPrinterName.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            string printerType = (cmbPrinterType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "thermal";
            string paperSize = (cmbPaperSize.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "80mm";

            var parameters = new Dictionary<string, string>
            {
                { "action",         "updateSettings" },
                { "userId",          SessionManager.UserId.ToString() },
                { "token",          SessionManager.Token },
                { "business_name",  txtBusinessName.Text.Trim() },
                { "address",        txtAddress.Text.Trim() },
                { "phone",          txtPhone.Text.Trim() },
                { "email",          txtEmail.Text.Trim() },
                { "gst_no",         txtGst.Text.Trim() },
                { "receipt_footer", txtReceiptFooter.Text.Trim() },
                { "currency",       string.IsNullOrWhiteSpace(txtCurrency.Text) ? "₹" : txtCurrency.Text.Trim() },
                { "printer_name",   printerName },   // ← was missing
                { "printer_type",   printerType },
                { "paper_size",     paperSize },
                { "allow_cash",     chkAllowCash.IsChecked   == true ? "1" : "0" },
                { "allow_online",   chkAllowOnline.IsChecked == true ? "1" : "0" }
            };

            try
            {
                using (var client = CreateHttpClient())
                {
                    var httpResp = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(parameters));

                    string json = await httpResp.Content.ReadAsStringAsync();

                    if (!httpResp.IsSuccessStatusCode)
                    {
                        // Show the actual HTTP status + any body returned by the server
                        MessageBox.Show(
                            $"Server returned HTTP {(int)httpResp.StatusCode} " +
                            $"({httpResp.StatusCode}).\n\nServer response:\n{json}",
                            "Save Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    var resp = JsonConvert.DeserializeObject<ApiResponse>(json);
                    if (resp?.Status == "success")
                        MessageBox.Show(savingPrinter ? "Printer settings saved!" : "Business info saved!",
                            "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    else
                        MessageBox.Show(
                            $"API error: {resp?.Message ?? "Unknown error."}\n\nRaw response:\n{json}",
                            "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        //  CHANGE PASSWORD MODAL
        // ════════════════════════════════════════════════════════════════════════

        private void OpenChangePasswordModal(object sender, MouseButtonEventArgs e)
        {
            txtUsername.Text = Username;
            txtNewPassword.Clear();
            txtConfirmPassword.Clear();
            ChangePasswordOverlay.Visibility = Visibility.Visible;
        }

        private void CloseChangePasswordModal(object sender, RoutedEventArgs e)
            => ChangePasswordOverlay.Visibility = Visibility.Collapsed;

        private async void UpdatePassword_Click(object sender, RoutedEventArgs e)
        {
            string email = txtUsername.Text.Trim();
            string newPass = txtNewPassword.Password;
            string confPass = txtConfirmPassword.Password;

            if (string.IsNullOrEmpty(email))
            { MessageBox.Show("Username is required.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            if (string.IsNullOrEmpty(newPass) || string.IsNullOrEmpty(confPass))
            { MessageBox.Show("Password fields cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            if (newPass != confPass)
            { MessageBox.Show("Passwords do not match.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            await ChangePasswordApiAsync(email, newPass);
        }

        private async Task ChangePasswordApiAsync(string email, string newPassword)
        {
            string domain = GetDomainName();
            if (string.IsNullOrEmpty(domain))
            { MessageBox.Show("Domain name is missing.", "Error", MessageBoxButton.OK, MessageBoxImage.Error); return; }

            try
            {
                using (var client = CreateHttpClient())
                {
                    var content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "action",      "changePassword" },
                        { "userId",      SessionManager.UserId.ToString() },
                        { "token",       SessionManager.Token },
                        { "email",       email },
                        { "newPassword", newPassword }
                    });

                    var httpResp = await client.PostAsync($"https://{domain}/index.php", content);
                    string json = await httpResp.Content.ReadAsStringAsync();

                    if (!httpResp.IsSuccessStatusCode)
                    {
                        MessageBox.Show(
                            $"Server returned HTTP {(int)httpResp.StatusCode}.\n\n{json}",
                            "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    var resp = JsonConvert.DeserializeObject<ApiResponse>(json);
                    if (resp?.Status == "success")
                    {
                        MessageBox.Show(resp.Message ?? "Password changed successfully!", "Success",
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        ChangePasswordOverlay.Visibility = Visibility.Collapsed;
                    }
                    else
                        MessageBox.Show(resp?.Message ?? "Failed to change password.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        //  WINDOW DRAG
        // ════════════════════════════════════════════════════════════════════════

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        // ════════════════════════════════════════════════════════════════════════
        //  NAVIGATION
        // ════════════════════════════════════════════════════════════════════════

        private void Route<T>(Func<T> factory) where T : Window
        {
            try { var w = factory(); this.Close(); w.Show(); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToDashboard(object s, RoutedEventArgs e) => Route(() => new MainWindow(Username, Role));
        private void RouteToCardDetails(object s, RoutedEventArgs e) => Route(() => new CardDetails(Username, Role));
        private void RouteToNewCard(object s, RoutedEventArgs e) => Route(() => new NewCard(Username, Role));
        private void RouteToCardReplacement(object s, RoutedEventArgs e) => Route(() => new CardReplacement(Username, Role));
        private void RouteToRechargePlans(object s, RoutedEventArgs e) => Route(() => new RechargePlans(Username, Role));
        private void RouteToRecharge(object s, RoutedEventArgs e) => Route(() => new Recharge(Username, Role));
        private void RouteToGameInfo(object s, RoutedEventArgs e) => Route(() => new GameInfo(Username, Role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) => Route(() => new GameRefund(Username, Role));
        private void RouteToPaymentDetails(object s, RoutedEventArgs e) => Route(() => new PaymentDetails(Username, Role));
        private void RouteToPremiumCustomers(object s, RoutedEventArgs e) => Route(() => new PremiumCustomers(Username, Role));
        private void RouteToManageUsers(object s, RoutedEventArgs e) => Route(() => new ManageUsers(Username, Role));
        private void LogoutButton_Click(object s, RoutedEventArgs e) => Route(() => new Login());
        private void backToDashbaord_Click(object s, RoutedEventArgs e) => Route(() => new MainWindow(Username, Role));

        // ════════════════════════════════════════════════════════════════════════
        //  API MODELS
        // ════════════════════════════════════════════════════════════════════════

        public class ApiResponse
        {
            [JsonProperty("status")] public string Status { get; set; }
            [JsonProperty("message")] public string Message { get; set; }
        }

        public class SettingsApiResponse
        {
            [JsonProperty("status")] public string Status { get; set; }
            [JsonProperty("message")] public string Message { get; set; }
            [JsonProperty("data")] public SettingsData Data { get; set; }
        }

        public class SettingsData
        {
            [JsonProperty("id")] public int Id { get; set; }
            [JsonProperty("business_name")] public string BusinessName { get; set; }
            [JsonProperty("address")] public string Address { get; set; }
            [JsonProperty("phone")] public string Phone { get; set; }
            [JsonProperty("email")] public string Email { get; set; }
            [JsonProperty("gst_no")] public string GstNo { get; set; }
            [JsonProperty("receipt_footer")] public string ReceiptFooter { get; set; }
            [JsonProperty("currency")] public string Currency { get; set; }
            [JsonProperty("printer_type")] public string PrinterType { get; set; }
            [JsonProperty("paper_size")] public string PaperSize { get; set; }
            [JsonProperty("allow_cash")] public int AllowCash { get; set; }
            [JsonProperty("allow_online")] public int AllowOnline { get; set; }
        }
    }
}