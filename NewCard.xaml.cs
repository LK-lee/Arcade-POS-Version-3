using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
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
    /// Interaction logic for NewCard.xaml
    /// </summary>
    public partial class NewCard : Window
    {
        #region Fields

        private HttpListener _httpListener;
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();
        private string Username;
        private string Role;
        private static readonly Regex _digitsOnly = new Regex("^[0-9]+$");

        // Serial Port Fields
        private readonly string secretPortFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Arcard", "SecureKey", "secretPort.txt"
        );
        private SerialPort _serialPort;
        private StringBuilder _rfidBuffer = new StringBuilder();
        private string Card_UID;

        // Plan Selection Fields
        private string selectedPlanId;
        private List<Plan> plans;

        #endregion

        #region Constructor

        public NewCard(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            DataContext = this;

            GetDomainNameFromFile();
            ImageLoad();
            LoadPlanDetailsAsync();
            HideMenusByUser();
            ConnectToPort();

            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting} {Username}";
        }

        #endregion

        #region Helper Methods

        // Helper method to get greeting based on system time
        private string GetGreeting()
        {
            var currentHour = DateTime.Now.Hour;

            if (currentHour >= 5 && currentHour < 12)
                return "Good Morning";
            else if (currentHour >= 12 && currentHour < 17)
                return "Good Afternoon";
            else if (currentHour >= 17 && currentHour < 21)
                return "Good Evening";
            else
                return "Good Night";
        }

        // Read domain name from secret file
        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (File.Exists(filePath))
                {
                    string domainName = File.ReadAllText(filePath);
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

        // Load logo and swipe card images
        private void ImageLoad()
        {
            Dictionary<string, Image> imagePaths = new Dictionary<string, Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1", Swipe }
            };

            foreach (var imageEntry in imagePaths)
            {
                string imagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", $"{imageEntry.Key}.png");

                if (File.Exists(imagePath))
                {
                    imageEntry.Value.Source = new BitmapImage(new Uri(imagePath));
                }
                else
                {
                    imageEntry.Value.Source = new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
                }
            }
        }

        // Hide menus based on user role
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

        // Log messages asynchronously
        private async Task LogMessageAsync(string message)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                // txtLog.AppendText($"{DateTime.Now}: {message}\n");
            });
        }

        #endregion

        #region Serial Port Methods

        // Connect to serial port for RFID reader
        private void ConnectToPort()
        {
            if (rrdevice.Visibility != Visibility.Visible)
            {
                Debug.WriteLine("rrdevice is hidden, skipping ConnectToPort().");
                return;
            }

            try
            {
                if (!File.Exists(secretPortFilePath))
                {
                    MessageBox.Show("Port settings file not found.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    SetPortStatus(false);
                    return;
                }

                string[] parts = File.ReadAllText(secretPortFilePath).Trim().Split(',');

                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out int baudrate) || baudrate <= 0)
                {
                    MessageBox.Show("Invalid data format in secretPort.txt.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    SetPortStatus(false);
                    return;
                }

                string port = parts[0].Trim();

                if (_serialPort != null && _serialPort.IsOpen)
                {
                    _serialPort.Close();
                }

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

                SetPortStatus(true);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show($"Access denied. Close other programs using {secretPortFilePath}.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                SetPortStatus(false);
            }
            catch (IOException ex)
            {
                MessageBox.Show($"Port I/O error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                SetPortStatus(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                SetPortStatus(false);
            }
        }

        // Update port status indicator
        private void SetPortStatus(bool isConnected)
        {
            Dispatcher.Invoke(() =>
            {
                if (isConnected)
                {
                    portstatus.Background = new SolidColorBrush(Colors.Green);
                    lblStatus.Foreground = new SolidColorBrush(Colors.Green);
                }
                else
                {
                    portstatus.Background = new SolidColorBrush(Colors.Red);
                    lblStatus.Foreground = new SolidColorBrush(Colors.Red);
                }
            });
        }

        private DateTime _lastScanTime = DateTime.MinValue;
        private string _lastUID = "";
        // Handle incoming RFID data from serial port
        private async void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string data = _serialPort.ReadExisting();

                if (string.IsNullOrEmpty(data))
                    return;

                _rfidBuffer.Append(data);

                // Process only when full UID received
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

                        Card_UID = uid;

                        ProcessUID(uid);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"RFID Error: {ex.Message}");
            }
        }


        // Process scanned UID

        private void ProcessUID(string uid)
        {
            Console.WriteLine($"Processing UID: {uid}");


            // instant UI feedback
            Dispatcher.Invoke(() =>
            {
                lblStatus.Content = "Card detected...";
                lblStatus.Foreground = Brushes.Blue;
            });

            _ = Task.Run(async () =>
            {
                var result = await CheckUIDViaLiveAPI(uid);

                if (result != null && result.status == "success")
                {
                    if (result.data.exists && result.data.data != null)
                    {
                        // ✅ EXISTING CARD → no delay
                        var card = result.data.data;

                        Dispatcher.Invoke(() =>
                        {
                            btnSubmit.IsEnabled = false;
                            lblStatus.Content = "Card already registered";
                            lblStatus.Foreground = Brushes.Red;


                            rrdevice.Visibility = Visibility.Visible;
                            newcardDetails.Visibility = Visibility.Hidden;

                            card_uid.Text = card.uid;
                            card_owner_name.Text = card.candName;
                            contact.Text = card.contactNo;

                            card_owner_name.IsEnabled = false;
                            contact.IsEnabled = false;
                        });
                        await Task.Delay(3000);

                        Dispatcher.Invoke(() =>
                        {
                            lblStatus.Content = "Scan Another Card";
                            lblStatus.Foreground = Brushes.Green;
                        });
                    }
                    else
                    {
                        // 🔥 STEP 1: show scanning success first
                        Dispatcher.Invoke(() =>
                        {
                            lblStatus.Content = "Scanned Successfully";
                            lblStatus.Foreground = Brushes.Blue;
                            btnSubmit.IsEnabled = true;
                        });

                        // 🔥 DELAY (non-blocking)
                        await Task.Delay(1500);

                        // 🔥 STEP 2: show registration UI
                        Dispatcher.Invoke(() =>
                        {
                            lblStatus.Content = "New Card - Register";
                            lblStatus.Foreground = Brushes.Green;

                            rrdevice.Visibility = Visibility.Hidden;
                            newcardDetails.Visibility = Visibility.Visible;

                            card_uid.Text = uid;
                            card_owner_name.Text = "";
                            paymentModeCombo.SelectedIndex = 0;
                            contact.Text = "";

                            card_owner_name.IsEnabled = true;
                            contact.IsEnabled = true;
                        });

                        // ⏳ wait 2 seconds (non-blocking)
                        //await Task.Delay(2000);

                        // 🔽 hide the message
                        //Dispatcher.Invoke(() =>
                        //{
                        //    lblStatus.Content = ""; // or "Fill details"
                        //});
                    }
                }
            });
        }

        // Check if UID already exists in database
        private async Task<CheckCardResponse> CheckUIDViaLiveAPI(string uid)
        {
            try
            {
                string domainName = GetDomainNameFromFile();

                var formData = new Dictionary<string, string>
        {
            { "action", "checkCard" },
            { "uid", uid },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                using (var client = new HttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domainName}/index.php",
                        new FormUrlEncodedContent(formData)
                    );

                    var json = await response.Content.ReadAsStringAsync();

                    return JsonConvert.DeserializeObject<CheckCardResponse>(json);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                return null;
            }
        }

        // Update UI based on UID check result
        private async Task UpdateUI(bool uidExists, string uid)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (uidExists)
                {
                    lblStatus.Content = "Card already exists, try a new card";
                    lblStatus.Foreground = new SolidColorBrush(Colors.Red);
                }
                else
                {
                    lblStatus.Content = "Scanned Successfully";
                    lblStatus.Foreground = new SolidColorBrush(Colors.Green);
                    rrdevice.Visibility = Visibility.Visible;
                    card_uid.Text = uid;
                }
            });

            await Task.Delay(2000);

            await Dispatcher.InvokeAsync(() =>
            {
                if (uidExists)
                {
                    lblStatus.Content = "Scan The Card..";
                    lblStatus.Foreground = new SolidColorBrush(Colors.Blue);
                    rrdevice.Visibility = Visibility.Visible;
                }
                else
                {
                    newcardDetails.Visibility = Visibility.Visible;
                    rrdevice.Visibility = Visibility.Hidden;
                }
            });
        }

        // Close serial port connection    olf function
        //private void ClosePort()
        //{
        //    if (_serialPort != null && _serialPort.IsOpen)
        //    {
        //        _serialPort.DataReceived -= SerialPort_DataReceived;
        //        _serialPort.Close();
        //        _serialPort.Dispose();
        //    }
        //}

            // New Funciton
        private void ClosePort()
        {
            try
            {
                if (_serialPort != null)
                {
                    _serialPort.DataReceived -= SerialPort_DataReceived;

                    if (_serialPort.IsOpen)
                    {
                        _serialPort.Close();
                    }

                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ClosePort Error: {ex.Message}");
            }
        }

        #endregion

        #region Plan Management

        // Load recharge plan details from API
        private async Task LoadPlanDetailsAsync()
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    await LogMessageAsync("Domain name is missing or invalid in the secret file.");
                    return;
                }

                string liveApiUrl = $"https://{domainName}/index.php";

                using (var client = new HttpClient())
                {
                    var url = liveApiUrl;
                    var postData = new FormUrlEncodedContent(new[]
                     {
                        new KeyValuePair<string, string>("action", "getPlans"),
                        new KeyValuePair<string, string>("userId", SessionManager.UserId.ToString()),
                        new KeyValuePair<string, string>("token", SessionManager.Token)
                    });

                    var response = await client.PostAsync(url, postData);

                    if (response.IsSuccessStatusCode)
                    {
                        var responseString = await response.Content.ReadAsStringAsync();
                        var apiResponse = JsonConvert.DeserializeObject<ApiResponse>(responseString);

                        if (apiResponse.Status == "success" && apiResponse.Data != null)
                        {
                            SetToggleButtonContent(apiResponse.Data);
                        }
                        else
                        {
                            MessageBox.Show("Failed to fetch plan details", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                    else
                    {
                        MessageBox.Show("Error: Unable to fetch data from the API", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Set toggle button content with plan details
        private void SetToggleButtonContent(List<Plan> fetchedPlans)
        {
            plans = fetchedPlans;

            if (plans.Count > 0) Toggle500.Content = $"{plans[0].recharge_points}";
            if (plans.Count > 1) Toggle1000.Content = $"{plans[1].recharge_points}";
            if (plans.Count > 2) Toggle1500.Content = $"{plans[2].recharge_points}";
            if (plans.Count > 3) Toggle2000.Content = $"{plans[3].recharge_points}";
        }

        // Handle toggle button selection
        private void ToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            var currentButton = sender as ToggleButton;

            // Uncheck all other toggle buttons
            foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
            {
                if (button != currentButton)
                {
                    button.IsChecked = false;
                }
            }

            if (currentButton.IsChecked == true)
            {
                selectedPlanId = GetPlanIdFromContent(currentButton.Content.ToString());

                // Clear custom recharge when plan is selected
                txtCustomRecharge.Text = string.Empty;
            }
        }

        // Handle custom recharge text changed - uncheck all plans
        private void CustomRecharge_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtCustomRecharge.Text))
            {
                // Uncheck all toggle buttons when custom amount is entered
                foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                {
                    button.IsChecked = false;
                }
                selectedPlanId = null; // Clear plan selection
            }
        }

        // Get plan ID from button content
        private string GetPlanIdFromContent(string content)
        {
            var selectedPlan = plans.FirstOrDefault(plan => plan.recharge_points == int.Parse(content));
            return selectedPlan?.PlanId;
        }

        #endregion

        #region Input Validation

        // Allow only digits in input
        private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !_digitsOnly.IsMatch(e.Text);
        }

        // Prevent pasting non-digit characters
        private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(DataFormats.Text))
            {
                string text = e.DataObject.GetData(DataFormats.Text) as string;
                if (!_digitsOnly.IsMatch(text))
                    e.CancelCommand();
            }
            else
            {
                e.CancelCommand();
            }
        }

        // Contact number validation - allow only digits
        private void Contact_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        // Contact number validation - disallow space key
        private void Contact_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space)
            {
                e.Handled = true;
            }
        }

        // Validate contact on lost focus
        private void Contact_LostFocus(object sender, RoutedEventArgs e)
        {
            ValidateContact();
        }

        // Contact validation logic
        private void ValidateContact()
        {
            if (string.IsNullOrWhiteSpace(contact.Text))
            {
                MessageBox.Show("Contact number is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (contact.Text.Length != 10)
            {
                MessageBox.Show("Contact number must be exactly 10 digits.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!contact.Text.All(char.IsDigit))
            {
                MessageBox.Show("Contact number can contain digits only.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        // Email validation using regex
        private bool IsValidEmail(string email)
        {
            var emailPattern = @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$";
            return Regex.IsMatch(email, emailPattern);
        }

        #endregion

        #region Form Submission

        // Submit registration form
        private async void SubmitForm(object sender, RoutedEventArgs e)
        {
            Button loginButton = sender as Button;
            if (loginButton != null)
            {
                loginButton.IsEnabled = false;
            }

            // Re-enable button after 2 seconds
            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(2);
            timer.Tick += (s, args) =>
            {
                if (loginButton != null) loginButton.IsEnabled = true;
                timer.Stop();
            };
            timer.Start();

            // Validate name - no numbers allowed
            if (string.IsNullOrEmpty(card_owner_name.Text.Trim()) || card_owner_name.Text.Any(char.IsDigit))
            {
                MessageBox.Show("Card owner name is required and cannot contain numbers.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate contact - must be 10 digits
            if (string.IsNullOrEmpty(contact.Text.Trim()) || contact.Text.Length != 10 || !contact.Text.All(char.IsDigit))
            {
                MessageBox.Show("Valid contact number is required (10 digits).", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate email format
            //if (string.IsNullOrEmpty(email.Text.Trim()) || !IsValidEmail(email.Text.Trim()))
            //{
            //    MessageBox.Show("Valid email address is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            //    return;
            //}

            // Validate email only if user entered one
            if (!string.IsNullOrWhiteSpace(email.Text.Trim()) &&
                !IsValidEmail(email.Text.Trim()))
            {
                MessageBox.Show("Please enter a valid email address.",
                    "Validation Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }
            // Validate plan selection OR custom recharge
            string customRecharge = txtCustomRecharge.Text.Trim();

            // 🔥 decide planId
            string planIdToSend = (!string.IsNullOrWhiteSpace(customRecharge) && int.TryParse(customRecharge, out int amt) && amt > 0)
    ? "CR"
    : (selectedPlanId ?? "");

            // 🔥 get payment mode from dropdown
            string paymentMode = (paymentModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";

            if (string.IsNullOrEmpty(selectedPlanId) && string.IsNullOrEmpty(customRecharge))
            {
                MessageBox.Show("Please select a recharge plan or enter a custom recharge amount.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate custom recharge if entered
            if (!string.IsNullOrEmpty(customRecharge))
            {
                if (!int.TryParse(customRecharge, out int amount) || amount <= 0)
                {
                    MessageBox.Show("Please enter a valid custom recharge amount.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            if (string.IsNullOrEmpty(paymentMode))
            {
                MessageBox.Show("Please select payment mode", "Validation Error");
                return;
            }

            // Prepare form data
            var formData = new Dictionary<string, string>
            {
                { "action", "register" },
                { "token", SessionManager.Token },
                { "userId", SessionManager.UserId.ToString() },

                { "uid", card_uid.Text.Trim() },
                { "name", card_owner_name.Text.Trim() },
                { "contact", contact.Text.Trim() },
                { "email", email.Text.Trim() },

                { "planId", planIdToSend },
                { "customRecharge", customRecharge },

                { "payment_mode", paymentMode }
            };

            await SubmitFormDataAsync(formData);
        }

        // POST form data to API
        private async Task SubmitFormDataAsync(Dictionary<string, string> formData)
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    await LogMessageAsync("Domain name is missing or invalid in the secret file.");
                    return;
                }

                string liveApiUrl = $"https://{domainName}/index.php";
                using (var client = new HttpClient())
                {
                    var url = liveApiUrl;
                    var content = new FormUrlEncodedContent(formData);

                    var response = await client.PostAsync(url, content);

                    if (response.IsSuccessStatusCode)
                    {
                        var responseString = await response.Content.ReadAsStringAsync();
                        var result = JsonConvert.DeserializeObject<RegisterCardResponse>(responseString);

                        if (result.status == "success")
                        {
                            MessageBox.Show(
                                $"Card Registered!\n\nUID: {result.data.uid}\nPoints: {result.data.totalPoints}",
                                "Success",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information
                            );

                            ClosePort();
                            var mainWindow = new MainWindow(Username, Role);
                            mainWindow.Show();
                            this.Close();
                        }
                        else
                        {
                            MessageBox.Show(result.message, "Error");
                        }

                        //MessageBox.Show(message.ToString(), "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                        //var mainWindow = new MainWindow(Username, Role);
                        //ClosePort();
                        //mainWindow.Show();
                        //this.Close();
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

        // Reset form fields
        private void ResetForm(object sender, RoutedEventArgs e)
        {
            card_owner_name.Text = "";
            contact.Text = "";
            email.Text = "";
            txtCustomRecharge.Text = "";

            // Uncheck all toggle buttons
            foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
            {
                button.IsChecked = false;
            }
            selectedPlanId = null;
        }

        #endregion

        #region API Response Models

        // Model to deserialize API response
        public class ApiResponse
        {
            public string Status { get; set; }
            public string Message { get; set; }
            public System.Collections.Generic.List<Plan> Data { get; set; }
        }

        // Model for recharge plan
        public class Plan
        {
            public string Id { get; set; }
            public string PlanId { get; set; }
            public int recharge_points { get; set; }
            public int new_card_bonus { get; set; }
            public int recharge_bonus { get; set; }
            public string CreatedAt { get; set; }
        }

        public class CheckCardResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public CheckCardWrapper data { get; set; }
        }

        public class CheckCardWrapper
        {
            public bool exists { get; set; }
            public CheckCardData data { get; set; }
        }

        public class CheckCardData
        {
            public string uid { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
        }

        public class RegisterCardResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public RegisterCardData data { get; set; }
        }

        public class RegisterCardData
        {
            public string uid { get; set; }
            public string name { get; set; }
            public string planId { get; set; }
            public int rechargePoints { get; set; }
            public int bonusPoints { get; set; }
            public int totalPoints { get; set; }
        }
        #endregion

        #region HTTP Listener

        // Respond with JSON to HTTP requests
        private async Task RespondWithJson(HttpListenerResponse response, int statusCode, object responseObject)
        {
            response.StatusCode = statusCode;
            response.ContentType = "application/json";

            var json = JsonConvert.SerializeObject(responseObject);
            byte[] buffer = Encoding.UTF8.GetBytes(json);
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.OutputStream.Close();
        }

        #endregion

        #region Navigation Methods

        // Enable window dragging
        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                this.DragMove();
            }
        }

        // Navigate to Dashboard
        private void RouteToDashboard(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                MainWindow RouteToDashboardWindow = new MainWindow(Username, Role);
                this.Close();
                RouteToDashboardWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                PremiumCustomers RTPC = new PremiumCustomers(Username, Role);
                ClosePort();
                // Close the current window (optional)
                this.Close();

                // Show the new window
                RTPC.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }

        // Navigate to Card Details
        private void RouteToCardDetails(Object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                CardDetails RouteToCardDetailsWindow = new CardDetails(Username, Role);
                RouteToCardDetailsWindow.Show();
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Navigate to Recharge Plans
        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                RechargePlans RouteToRechargePlansWindow = new RechargePlans(Username, Role);
                this.Close();
                RouteToRechargePlansWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // Navigate to Recharge
        private void RouteToRecharge(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                Recharge RouteToRechargeWindow = new Recharge(Username, Role);
                RouteToRechargeWindow.Show();
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Navigate to Game Info
        private void RouteToGameInfo(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                GameInfo RouteToGameInfoWindow = new GameInfo(Username, Role);
                this.Close();
                RouteToGameInfoWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        
              private void RouteToCardReplacement(object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                CardReplacement RouteToCardReplacementWindow = new CardReplacement(Username, Role);
                this.Close();
                RouteToCardReplacementWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }



        // Navigate to Payment Details
        private void RouteToPaymentDetails(Object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                PaymentDetails RouteToPaymentDetailsWindow = new PaymentDetails(Username, Role);
                this.Close();
                RouteToPaymentDetailsWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // Navigate to Manage Users
        private void RouteToManageUsers(Object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                ManageUsers RouteToManageUsersWindow = new ManageUsers(Username, Role);
                this.Close();
                RouteToManageUsersWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // Navigate to Settings
        private void RouteToSettings(Object sender, RoutedEventArgs e)
        {
            ClosePort();
            try
            {
                Settings RouteToSettingsWindow = new Settings(Username, Role);
                this.Close();
                RouteToSettingsWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // Logout and return to login screen
        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ClosePort();
                Login RouteToLoginWindow = new Login();
                this.Close();
                RouteToLoginWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }


        private void BackToScanner_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Reset form fields first
                card_uid.Text = "";
                card_owner_name.Text = "";
                contact.Text = "";
                email.Text = "";
                txtCustomRecharge.Text = "";

                // Reset payment mode
                paymentModeCombo.SelectedIndex = 0;

                // Reset plan toggle buttons
                foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                {
                    button.IsChecked = false;
                }
                selectedPlanId = null;

                // Re-enable editable fields
                card_owner_name.IsEnabled = true;
                contact.IsEnabled = true;

                // Clear RFID state BEFORE showing scanner
                _rfidBuffer.Clear();
                _lastUID = "";
                _lastScanTime = DateTime.MinValue;
                Card_UID = null;

                // Reset status label
                lblStatus.Content = "Scan The Card..";
                lblStatus.Foreground = Brushes.White;
                btnSubmit.IsEnabled = false;

                // Hide form, show scanner — do this LAST
                newcardDetails.Visibility = Visibility.Hidden;
                rrdevice.Visibility = Visibility.Visible;

                // Re-attach serial port if it got disconnected or lost its handler
                EnsurePortConnected();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // Ensures serial port is open and event handler is attached
        private void EnsurePortConnected()
        {
            try
            {
                if (_serialPort == null || !_serialPort.IsOpen)
                {
                    // Port was closed or disposed — reconnect fully
                    ConnectToPort();
                    return;
                }

                // Port is open but re-attach handler defensively (remove first to avoid duplicates)
                _serialPort.DataReceived -= SerialPort_DataReceived;
                _serialPort.DataReceived += SerialPort_DataReceived;

                SetPortStatus(true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EnsurePortConnected Error: {ex.Message}");
                SetPortStatus(false);
            }
        }

        #endregion
    }
}