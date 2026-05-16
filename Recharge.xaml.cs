using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Newtonsoft.Json;

namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for Recharge.xaml
    /// </summary>
    public partial class Recharge : Window
    {
        // ─────────────────────────────────────────────
        // Fields
        // ─────────────────────────────────────────────
        private HttpListener _httpListener;
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

        private string Username;
        private string Role;

        private string Card_UID;
        private SerialPort _serialPort;
        private StringBuilder _rfidBuffer = new StringBuilder();

        private List<Plan> plans;
        private string selectedPlanId;
        private string selectedPaymentType; // e.g. "CASH" | "UPI" | "CARD"
        private bool _isProcessingUID = false;

        private readonly string secretPortFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Arcard", "SecureKey", "secretPort.txt"
        );

        // ─────────────────────────────────────────────
        // Constructor
        // ─────────────────────────────────────────────
        public Recharge(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;

            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting} {Username}";
            DataContext = this;

            loadImage();
            _ = LoadPlanDetailsAsync();
            GetDomainNameFromFile();
            HideMenusByUser();
            ConnectToPort();
        }

        // ─────────────────────────────────────────────
        // Greeting Helper
        // ─────────────────────────────────────────────
        private string GetGreeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour >= 5 && hour < 12) return "Good Morning";
            if (hour >= 12 && hour < 17) return "Good Afternoon";
            if (hour >= 17 && hour < 21) return "Good Evening";
            return "Good Night";
        }

        // ─────────────────────────────────────────────
        // Serial Port / RFID
        // ─────────────────────────────────────────────
        private void ConnectToPort()
        {
            Debug.WriteLine("🔌 Attempting to connect to RFID port...");

            try
            {
                if (!File.Exists(secretPortFilePath))
                {
                    MessageBox.Show("❌ Port settings file not found.");
                    SetPortStatus(false);
                    return;
                }

                string[] parts = File.ReadAllText(secretPortFilePath).Trim().Split(',');

                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out int baudrate))
                {
                    MessageBox.Show("❌ Invalid port config.");
                    SetPortStatus(false);
                    return;
                }

                string port = parts[0].Trim();

                if (_serialPort != null)
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.DataReceived -= SerialPort_DataReceived;
                        _serialPort.Close();
                    }
                    _serialPort.Dispose();
                }

                _serialPort = new SerialPort(port, baudrate, Parity.None, 8, StopBits.One)
                {
                    Handshake = Handshake.None,
                    Encoding = Encoding.ASCII
                };

                _serialPort.DataReceived += SerialPort_DataReceived;
                _serialPort.Open();

                //Debug.WriteLine("✅ Port Connected");
                //MessageBox.Show("✅ Port Connected");

                SetPortStatus(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ Port Error: " + ex.Message);
                SetPortStatus(false);
            }
        }

        private void SetPortStatus(bool isConnected)
        {
            Dispatcher.Invoke(() =>
            {
                var color = isConnected ? Colors.Green : Colors.Red;
                portstatus.Background = new SolidColorBrush(color);
                lblStatus.Foreground = new SolidColorBrush(color);
            });
        }

        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string receivedData = _serialPort.ReadExisting();
                _rfidBuffer.Append(receivedData);

                string raw = _rfidBuffer.ToString();

                Debug.WriteLine("📥 RAW: " + raw);

                int newlineIndex = raw.IndexOfAny(new[] { '\r', '\n' });
                if (newlineIndex < 0)
                    return;

                string uid = raw.Substring(0, newlineIndex).Trim();
                _rfidBuffer.Clear();

                if (string.IsNullOrEmpty(uid))
                    return;

                Debug.WriteLine("🎯 UID: " + uid);

                // ✅ CRITICAL: move to UI thread
                Dispatcher.Invoke(() =>
                {
                    //MessageBox.Show("📡 UID SCANNED: " + uid);
                    ProcessUID(uid);
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("❌ Serial Error: " + ex.Message);
                _rfidBuffer.Clear();
            }
        }

        private async void ProcessUID(string uid)
        {
            if (_isProcessingUID) return;

            _isProcessingUID = true;

            try
            {
                //Debug.WriteLine("🔥 ProcessUID: " + uid);
                //MessageBox.Show("🔥 Processing UID: " + uid);

                bool uidExists = await CheckUIDViaLiveAPI(uid);

                //Debug.WriteLine("📊 UID Exists: " + uidExists);
                //MessageBox.Show("📊 Exists Result: " + uidExists);

                await UpdateUI(uidExists, uid);
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ ProcessUID Error: " + ex.Message);
            }
            finally
            {
                await Task.Delay(1000);
                _isProcessingUID = false;
            }
        }

        private async Task<bool> CheckUIDViaLiveAPI(string uid)
        {
            try
            {
                string domainName = GetDomainNameFromFile();

                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("❌ Domain missing");
                    return false;
                }

                string apiUrl = $"https://{domainName}/index.php";

                //MessageBox.Show("🌐 Calling API");

                var formData = new Dictionary<string, string>
        {
            { "action", "checkRechargeCard" },
            { "uid", uid },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                using (var client = new HttpClient())
                {
                    var response = await client.PostAsync(apiUrl, new FormUrlEncodedContent(formData));

                    if (!response.IsSuccessStatusCode)
                    {
                        MessageBox.Show("❌ API HTTP Error: " + response.StatusCode);
                        return false;
                    }

                    string responseData = await response.Content.ReadAsStringAsync();

                    //Debug.WriteLine("📩 API RESPONSE: " + responseData);
                    //MessageBox.Show("📩 API RESPONSE:\n" + responseData);

                    dynamic json = JsonConvert.DeserializeObject(responseData);

                    string status = Convert.ToString(json.status);

                    if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show("❌ API Status Failed");
                        return false;
                    }

                    bool exists = Convert.ToBoolean(json.data.exists);

                    if (!exists)
                    {
                        //MessageBox.Show("❌ Card NOT FOUND");
                        return false;
                    }

                    string name = Convert.ToString(json.data.data.candName);
                    string uidValue = Convert.ToString(json.data.data.uid);

                    card_username.Content = name;
                    card_uid.Content = uidValue;

                    //MessageBox.Show("✅ Card FOUND");

                    return true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ API Error: " + ex.Message);
                return false;
            }
        }


        private async Task UpdateUI(bool uidExists, string uid)
        {
            if (!uidExists)
            {
                //MessageBox.Show("🚫 UI: Card Not Exists");

                lblStatus.Content = "Card Not exists, try a new card";
                lblStatus.Foreground = new SolidColorBrush(Colors.Red);

                rrdevice.Visibility = Visibility.Visible;
                newcardDetails.Visibility = Visibility.Hidden;

                return;
            }

            //MessageBox.Show("✅ UI: Card Exists");

            lblStatus.Content = "Scanned Successfully";
            lblStatus.Foreground = new SolidColorBrush(Colors.Green);

            await Task.Delay(1500);

            rrdevice.Visibility = Visibility.Hidden;
            newcardDetails.Visibility = Visibility.Visible;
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

        // ─────────────────────────────────────────────
        // Plan Toggle Buttons — mutual exclusion
        // ─────────────────────────────────────────────
        private void ToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            var current = sender as ToggleButton;

            // Uncheck all plan buttons except the active one
            foreach (var btn in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
            {
                if (btn != current)
                    btn.IsChecked = false;
            }

            if (current?.IsChecked == true)
            {
                selectedPlanId = GetPlanIdFromContent(current.Content.ToString());

                // Mirror selected plan value into the custom recharge textbox
                txtCustomRecharge.Text = current.Content.ToString();
            }
        }

        private string GetPlanIdFromContent(string content)
        {
            var plan = plans?.FirstOrDefault(p => p.RechargePoints.ToString() == content);
            return plan?.PlanId;
        }

        // ─────────────────────────────────────────────
        // Payment Type Toggle Buttons — mutual exclusion
        // ─────────────────────────────────────────────
        private void PaymentType_Checked(object sender, RoutedEventArgs e)
        {
            var current = sender as ToggleButton;

            foreach (var btn in new[] { ToggleCash, ToggleOnline })
            {
                if (btn != current)
                    btn.IsChecked = false;
            }

            if (current?.IsChecked == true)
            {
                if (current.Content.ToString() == "CASH")
                    selectedPaymentType = "Cash";
                else
                    selectedPaymentType = "Online"; // UPI + CARD → Online
            }
        }

        // ─────────────────────────────────────────────
        // Plan Loading from API
        // ─────────────────────────────────────────────
        private async Task LoadPlanDetailsAsync()
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    await LogMessageAsync("Domain name is missing or invalid.");
                    return;
                }

                string liveApiUrl = $"https://{domainName}/index.php";

                using (var client = new HttpClient())
                {
                    var postData = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("action", "getPlans"),
                        new KeyValuePair<string, string>("userId", SessionManager.UserId.ToString()),
                        new KeyValuePair<string, string>("token", SessionManager.Token)
                    });

                    var response = await client.PostAsync(liveApiUrl, postData);

                    if (response.IsSuccessStatusCode)
                    {
                        string responseString = await response.Content.ReadAsStringAsync();
                        var apiResponse = JsonConvert.DeserializeObject<ApiResponse>(responseString);

                        if (apiResponse.Status == "success" && apiResponse.Data != null)
                            SetToggleButtonContent(apiResponse.Data);
                        else
                            MessageBox.Show("Failed to fetch plan details.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    else
                    {
                        MessageBox.Show("Error: Unable to fetch data from the API.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SetToggleButtonContent(List<Plan> fetchedPlans)
        {
            plans = fetchedPlans;

            if (plans.Count > 0) Toggle500.Content = plans[0].RechargePoints.ToString();
            if (plans.Count > 1) Toggle1000.Content = plans[1].RechargePoints.ToString();
            if (plans.Count > 2) Toggle1500.Content = plans[2].RechargePoints.ToString();
            if (plans.Count > 3) Toggle2000.Content = plans[3].RechargePoints.ToString();
        }

        // ─────────────────────────────────────────────
        // Submit Form
        // ─────────────────────────────────────────────
        private async void SubmitForm(object sender, RoutedEventArgs e)
        {
            int.TryParse(txtCustomRecharge.Text.Trim(), out int customValue);

            // 🔥 FORCE custom mode if user entered value
            if (customValue > 0 && string.IsNullOrEmpty(selectedPlanId))
            {
                selectedPlanId = "CR";
            }

            // ✅ VALIDATION FIRST
            if (string.IsNullOrEmpty(selectedPlanId))
            {
                MessageBox.Show("Select a plan or enter custom amount");
                return;
            }

            if (selectedPlanId == "CR" && customValue <= 0)
            {
                MessageBox.Show("Enter valid custom recharge amount");
                return;
            }

            if (string.IsNullOrEmpty(selectedPaymentType))
            {
                MessageBox.Show("Select payment type");
                return;
            }

            // ✅ CREATE formData FIRST
            var formData = new Dictionary<string, string>
    {
        { "action", "recharge" },
        { "uid", card_uid.Content.ToString().Trim() },
        { "token", SessionManager.Token },
        { "userId", SessionManager.UserId.ToString() },
        { "payment_mode", selectedPaymentType.ToLower() }
    };

            // ✅ THEN ADD PLAN / CUSTOM
            if (selectedPlanId != "CR")
            {
                formData.Add("planId", selectedPlanId);
            }
            else
            {
                formData.Add("planId", "CR");
                formData.Add("customRecharge", customValue.ToString());
            }

            // ✅ DEBUG (OPTIONAL - KEEP INSIDE METHOD)
            foreach (var item in formData)
            {
                Debug.WriteLine($"{item.Key}: {item.Value}");
            }

            // Disable button
            Button submitButton = sender as Button;
            if (submitButton != null) submitButton.IsEnabled = false;

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, args) =>
            {
                if (submitButton != null) submitButton.IsEnabled = true;
                timer.Stop();
            };
            timer.Start();

            ClosePort();

            await SubmitFormDataAsync(formData);
        }

        private async Task SubmitFormDataAsync(Dictionary<string, string> formData)
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    await LogMessageAsync("Domain name is missing or invalid.");
                    return;
                }

                string liveApiUrl = $"https://{domainName}/index.php";

                using (var client = new HttpClient())
                {
                    var content = new FormUrlEncodedContent(formData);
                    var response = await client.PostAsync(liveApiUrl, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string responseString = await response.Content.ReadAsStringAsync();
                        dynamic jsonResponse = JsonConvert.DeserializeObject(responseString);
                        string message = jsonResponse.message.ToString();

                        MessageBox.Show(message, "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                        var mainWindow = new MainWindow(Username, Role);
                        mainWindow.Show();
                        this.Close();
                    }
                    else
                    {
                        MessageBox.Show("Failed to submit form.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─────────────────────────────────────────────
        // Navigation / Routing
        // ─────────────────────────────────────────────
        private void BackBtn(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new MainWindow(Username, Role));
        }

        private void RouteToDashboard(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new MainWindow(Username, Role));
        }

        private void RouteToCardDetails(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new CardDetails(Username, Role));
        }

        private void RouteToNewCard(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new NewCard(Username, Role));
        }
        private void RouteToCardReplacement(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new CardReplacement(Username, Role));
        }
      

        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new RechargePlans(Username, Role));
        }

        private void RouteToGameInfo(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new GameInfo(Username, Role));
        }

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new PaymentDetails(Username, Role));
        }

        private void RouteToManageUsers(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new ManageUsers(Username, Role));
        }

        private void RouteToSettings(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new Settings(Username, Role));
        }

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new PremiumCustomers(Username, Role));
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new Login());
        }

        /// <summary>
        /// Generic navigator: opens the new window, closes current. 
        /// Any exception is shown in a MessageBox.
        /// </summary>
        private void NavigateTo(Func<Window> factory)
        {
            try
            {
                Window w = factory();
                this.Close();
                w.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Navigation Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─────────────────────────────────────────────
        // Misc Helpers
        // ─────────────────────────────────────────────
        private void HideMenusByUser()
        {
            if (this.Role == "User")
            {
                MenuRechargePlans.Visibility = Visibility.Collapsed;
                MenuGameInfo.Visibility = Visibility.Collapsed;
                MenuPaymentDetails.Visibility = Visibility.Collapsed;
                MenuManageUsersItem.Visibility = Visibility.Collapsed;
                MenuSettingsItem.Visibility = Visibility.Collapsed;
            }
        }

        private void loadImage()
        {
            var imagePaths = new Dictionary<string, Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1", Swipe     }
            };

            foreach (var entry in imagePaths)
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", $"{entry.Key}.png");

                entry.Value.Source = File.Exists(path)
                    ? new BitmapImage(new Uri(path))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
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
                else
                    throw new FileNotFoundException("Secret file not found.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name: {ex.Message}");
                return string.Empty;
            }
        }

        private async Task LogMessageAsync(string message)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                Debug.WriteLine($"{DateTime.Now}: {message}");
            });
        }

        private async Task RespondWithJson(HttpListenerResponse response, int statusCode, object responseObject)
        {
            response.StatusCode = statusCode;
            response.ContentType = "application/json";

            var json = JsonConvert.SerializeObject(responseObject);
            byte[] buf = Encoding.UTF8.GetBytes(json);
            await response.OutputStream.WriteAsync(buf, 0, buf.Length);
            response.OutputStream.Close();
        }

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();
        }

        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Clear plan selection when user types a custom value
            if (sender is TextBox tb)
            {
                if (!string.IsNullOrWhiteSpace(tb.Text))
                {
                    foreach (var btn in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                        btn.IsChecked = false;

                    selectedPlanId = "CR";
                }
            }
        }

        // ─────────────────────────────────────────────
        // Models
        // ─────────────────────────────────────────────
        public class ApiResponse
        {
            public string Status { get; set; }
            public string Message { get; set; }
            public List<Plan> Data { get; set; }
        }

        public class Plan
        {
            [JsonProperty("id")]
            public int Id { get; set; }

            [JsonProperty("planId")]
            public string PlanId { get; set; }

            [JsonProperty("planName")]
            public string PlanName { get; set; }

            [JsonProperty("recharge_points")]
            public int RechargePoints { get; set; }

            [JsonProperty("new_card_bonus")]
            public int NewCardBonus { get; set; }

            [JsonProperty("recharge_bonus")]
            public int RechargeBonus { get; set; }

            [JsonProperty("amount")]
            public string Amount { get; set; }
        }
    }
}