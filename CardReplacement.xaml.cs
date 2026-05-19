   using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;

namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for CardReplacement.xaml
    /// </summary>
    public partial class CardReplacement : Window
    {
        #region Fields

        private string Username;
        private string Role;

        // Serial Port Fields (for scanning new card)
        private readonly string secretPortFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Arcard", "SecureKey", "secretPort.txt"
        );
        private SerialPort _serialPort;
        private StringBuilder _rfidBuffer = new StringBuilder();

        private bool _isScanningMode = false;
        private DateTime _lastScanTime = DateTime.MinValue;
        private string _lastUID = "";

        // Holds the fetched customer data
        private string _foundOldUID = "";

        #endregion

        #region Constructor

        public CardReplacement(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;

            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting}, {Username}";

            ImageLoad();
            HideMenusByUser();
        }

        #endregion

        #region Helper Methods

        private string GetGreeting()
        {
            var h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (File.Exists(filePath))
                    return File.ReadAllText(filePath).Trim();

                throw new FileNotFoundException("Secret file not found.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name: {ex.Message}");
                return string.Empty;
            }
        }

        private void ImageLoad()
        {
            var imagePaths = new Dictionary<string, Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1",  SwipeImage }
            };

            foreach (var entry in imagePaths)
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", $"{entry.Key}.png");
                entry.Value.Source = File.Exists(path)
                    ? new BitmapImage(new Uri(path))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
        }

        private void HideMenusByUser()
        {
            if (Role == "User")
            {
                MenuRechargePlans.Visibility = Visibility.Collapsed;
                MenuGameInfo.Visibility = Visibility.Collapsed;
                MenuPaymentDetails.Visibility = Visibility.Collapsed;
                MenuManageUsersItem.Visibility = Visibility.Collapsed;
                MenuSettingsItem.Visibility = Visibility.Collapsed;
            }
        }

        #endregion

        #region Serial Port / Scan Methods

        private void ScanNewCard_Click(object sender, RoutedEventArgs e)
        {
            // Show scan overlay, hide form
            cardReplacementForm.Visibility = Visibility.Collapsed;
            pnlScanning.Visibility = Visibility.Visible;
            lblScannerStatus.Content = "Waiting for Scan";
            lblScannerStatus.Foreground = Brushes.White;
            _isScanningMode = true;

            ConnectToPort();
        }

        private void CancelScan_Click(object sender, RoutedEventArgs e)
        {
            _isScanningMode = false;
            ClosePort();
            pnlScanning.Visibility = Visibility.Collapsed;
            cardReplacementForm.Visibility = Visibility.Visible;
        }

        private void ConnectToPort()
        {
            try
            {
                if (!File.Exists(secretPortFilePath))
                {
                    MessageBox.Show("Port settings file not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string[] parts = File.ReadAllText(secretPortFilePath).Trim().Split(',');

                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out int baudrate) || baudrate <= 0)
                {
                    MessageBox.Show("Invalid data format in secretPort.txt.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string port = parts[0].Trim();

                if (_serialPort != null && _serialPort.IsOpen)
                    _serialPort.Close();

                _serialPort = new SerialPort
                {
                    PortName = port,
                    BaudRate = baudrate,
                    Parity = Parity.None,
                    DataBits = 8,
                    StopBits = StopBits.One,
                    Handshake = Handshake.None,
                    ReadTimeout = 100,
                    Encoding = Encoding.ASCII
                };

                _serialPort.DataReceived += SerialPort_DataReceived;
                _serialPort.Open();
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show($"Access denied. Close other programs using the port.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (IOException ex)
            {
                MessageBox.Show($"Port I/O error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (!_isScanningMode) return;

                string data = _serialPort.ReadExisting();
                if (string.IsNullOrEmpty(data)) return;

                _rfidBuffer.Append(data);

                if (_rfidBuffer.ToString().Contains("\n"))
                {
                    string uid = _rfidBuffer.ToString().Trim();
                    _rfidBuffer.Clear();

                    if (!string.IsNullOrEmpty(uid) && uid.Length > 3)
                    {
                        if (uid == _lastUID && (DateTime.Now - _lastScanTime).TotalMilliseconds < 1000)
                            return;

                        _lastUID = uid;
                        _lastScanTime = DateTime.Now;

                        await ProcessScannedUID(uid);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"RFID Error: {ex.Message}");
            }
        }

        private async Task ProcessScannedUID(string uid)
        {
            Dispatcher.Invoke(() =>
            {
                lblScannerStatus.Content = "Card detected...";
                lblScannerStatus.Foreground = Brushes.Blue;
            });

            var result = await CheckNewCardViaAPI(uid);

            if (result == null)
            {
                Dispatcher.Invoke(() =>
                {
                    lblScannerStatus.Content = "API Error. Try again.";
                    lblScannerStatus.Foreground = Brushes.Red;
                });
                return;
            }

            if (result.status == "success")
            {
                if (result.data != null && result.data.exists)
                {
                    // Card already registered - reject
                    Dispatcher.Invoke(() =>
                    {
                        lblScannerStatus.Content = "Card already registered! Use a new card.";
                        lblScannerStatus.Foreground = Brushes.Red;
                    });

                    await Task.Delay(2000);

                    Dispatcher.Invoke(() =>
                    {
                        lblScannerStatus.Content = "Waiting for Scan";
                        lblScannerStatus.Foreground = Brushes.White;
                    });
                }
                else
                {
                    // Card is new - accept it
                    Dispatcher.Invoke(() =>
                    {
                        lblScannerStatus.Content = "Scanned Successfully!";
                        lblScannerStatus.Foreground = Brushes.LightGreen;
                    });

                    await Task.Delay(1000);

                    _isScanningMode = false;
                    ClosePort();

                    Dispatcher.Invoke(() =>
                    {
                        txt_new_uid.Text = uid;
                        lblScanStatus.Text = "✔ New card scanned successfully.";
                        lblScanStatus.Foreground = Brushes.LightGreen;

                        pnlScanning.Visibility = Visibility.Collapsed;
                        cardReplacementForm.Visibility = Visibility.Visible;

                        CheckAndEnableSave();
                    });
                }
            }
            else
            {
                Dispatcher.Invoke(() =>
                {
                    lblScannerStatus.Content = "Error checking card. Try again.";
                    lblScannerStatus.Foreground = Brushes.Red;
                });
            }
        }

        private async Task<CheckNewCardResponse> CheckNewCardViaAPI(string uid)
        {
            try
            {
                string domain = GetDomainNameFromFile();
                var formData = new Dictionary<string, string>
                {
                    { "action", "checkNewCard" },
                    { "new_uid", uid },
                    { "token", SessionManager.Token },
                    { "userId", SessionManager.UserId.ToString() }
                };

                using (var client = new HttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(formData));

                    var json = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<CheckNewCardResponse>(json);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"CheckNewCard error: {ex.Message}");
                return null;
            }
        }

        private void ClosePort()
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                _serialPort.DataReceived -= SerialPort_DataReceived;
                _serialPort.Close();
                _serialPort.Dispose();
            }
        }

        #endregion

        #region Customer Search

        private async void SearchCustomer_Click(object sender, RoutedEventArgs e)
        {
            string phone = txt_phone.Text.Trim();

            if (string.IsNullOrEmpty(phone) || phone.Length != 10)
            {
                MessageBox.Show("Please enter a valid 10-digit phone number.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            btnSearchCustomer.IsEnabled = false;
            lblFormStatus.Text = "Searching...";
            lblFormStatus.Foreground = Brushes.LightSkyBlue;

            var result = await SearchCustomerViaAPI(phone);

            btnSearchCustomer.IsEnabled = true;

            if (result == null || result.status != "success" || result.data == null || result.data.Count == 0)
            {
                lblFormStatus.Text = "No customer found with this phone number.";
                lblFormStatus.Foreground = Brushes.Orange;
                pnlCustomerInfo.Visibility = Visibility.Collapsed;
                _foundOldUID = "";
                btnSave.IsEnabled = false;
                return;
            }

            // Take first match
            var customer = result.data[0];

            if (customer.status == "0" || customer.status == 0.ToString())
            {
                lblFormStatus.Text = "This customer's card is already inactive/lost.";
                lblFormStatus.Foreground = Brushes.Orange;
                pnlCustomerInfo.Visibility = Visibility.Collapsed;
                _foundOldUID = "";
                btnSave.IsEnabled = false;
                return;
            }

            _foundOldUID = customer.uid ?? "";
            txt_cust_name.Text = customer.candName ?? "";
            txt_old_uid.Text = customer.uid ?? "";
            txt_balance.Text = customer.totalPoints_balance?.ToString() ?? "0";

            lblFormStatus.Text = "Customer found!";
            lblFormStatus.Foreground = Brushes.LightGreen;
            pnlCustomerInfo.Visibility = Visibility.Visible;

            CheckAndEnableSave();
        }

        private async Task<SearchCustomerResponse> SearchCustomerViaAPI(string keyword)
        {
            try
            {
                string domain = GetDomainNameFromFile();
                var formData = new Dictionary<string, string>
                {
                    { "action", "searchCustomer" },
                    { "keyword", keyword },
                    { "token", SessionManager.Token },
                    { "userId", SessionManager.UserId.ToString() }
                };

                using (var client = new HttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(formData));

                    var json = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<SearchCustomerResponse>(json);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Search error: {ex.Message}", "Error");
                return null;
            }
        }

        private void CheckAndEnableSave()
        {
            bool hasNewUID = !string.IsNullOrEmpty(txt_new_uid.Text.Trim());
            bool hasOldUID = !string.IsNullOrEmpty(_foundOldUID);
            btnSave.IsEnabled = hasNewUID && hasOldUID;
        }

        #endregion

        #region Transfer Card

        private async void TransferCard_Click(object sender, RoutedEventArgs e)
        {
            string newUID = txt_new_uid.Text.Trim();
            string oldUID = _foundOldUID;

            if (string.IsNullOrEmpty(newUID) || string.IsNullOrEmpty(oldUID))
            {
                MessageBox.Show("Please scan a new card and search for the customer first.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (newUID == oldUID)
            {
                MessageBox.Show("New card and old card cannot be the same.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show(
                $"Transfer card from UID: {oldUID} to new UID: {newUID}?\n\nThis action cannot be undone.",
                "Confirm Transfer",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            btnSave.IsEnabled = false;
            lblFormStatus.Text = "Transferring...";
            lblFormStatus.Foreground = Brushes.LightSkyBlue;

            await SubmitTransferAsync(oldUID, newUID);
        }

        private async Task SubmitTransferAsync(string oldUID, string newUID)
        {
            try
            {
                string domain = GetDomainNameFromFile();
                var formData = new Dictionary<string, string>
                {
                    { "action", "transferCard" },
                    { "old_uid", oldUID },
                    { "new_uid", newUID },
                    { "token", SessionManager.Token },
                    { "userId", SessionManager.UserId.ToString() }
                };

                using (var client = new HttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(formData));

                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonConvert.DeserializeObject<TransferCardResponse>(json);

                    if (result?.status == "success")
                    {
                        MessageBox.Show(
                            $"Card Transferred Successfully!\n\nOld UID: {result.data?.old_uid}\nNew UID: {result.data?.new_uid}\nTransferred Points: {result.data?.transferred_points}",
                            "Success",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);

                        ClosePort();
                        var mainWindow = new MainWindow(Username, Role);
                        mainWindow.Show();
                        this.Close();
                    }
                    else
                    {
                        lblFormStatus.Text = result?.message ?? "Transfer failed.";
                        lblFormStatus.Foreground = Brushes.Red;
                        btnSave.IsEnabled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                btnSave.IsEnabled = true;
            }
        }

        #endregion

        #region Input Validation

        private void PhoneOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void Phone_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space)
                e.Handled = true;
        }

        #endregion

        #region Navigation Methods

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                MainWindow w = new MainWindow(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void RouteToDashboard(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                MainWindow w = new MainWindow(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }
        private void RouteToGameRefund(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                GameRefund w = new GameRefund(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToCardDetails(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                CardDetails w = new CardDetails(Username, Role);
                w.Show();
                this.Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToNewCard(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                NewCard w = new NewCard(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                RechargePlans w = new RechargePlans(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToRecharge(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                Recharge w = new Recharge(Username, Role);
                w.Show();
                this.Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToGameInfo(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                GameInfo w = new GameInfo(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                PaymentDetails w = new PaymentDetails(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                PremiumCustomers w = new PremiumCustomers(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToManageUsers(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                ManageUsers w = new ManageUsers(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToSettings(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                Settings w = new Settings(Username, Role);
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                Login w = new Login();
                this.Close();
                w.Show();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        #endregion

        #region API Response Models

        public class CheckNewCardResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public CheckNewCardWrapper data { get; set; }
        }

        public class CheckNewCardWrapper
        {
            public bool exists { get; set; }
            public CheckNewCardData data { get; set; }
        }

        public class CheckNewCardData
        {
            public string uid { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
        }

        public class SearchCustomerResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public List<CustomerData> data { get; set; }
        }

        public class CustomerData
        {
            public string uid { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
            public string status { get; set; }
            public object totalPoints_balance { get; set; }
        }

        public class TransferCardResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public TransferCardData data { get; set; }
        }

        public class TransferCardData
        {
            public string old_uid { get; set; }
            public string new_uid { get; set; }
            public int transferred_points { get; set; }
        }

        #endregion
    }
}