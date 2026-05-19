using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Printing;          // PrintDocument — requires System.Drawing assembly ref
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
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

// Aliases — resolve ambiguity between System.Drawing and System.Windows.Media
using DrawingFont = System.Drawing.Font;
using DrawingFontStyle = System.Drawing.FontStyle;
using DrawingBrushes = System.Drawing.Brushes;
using DrawingPen = System.Drawing.Pen;
using DrawingColor = System.Drawing.Color;
using DrawingRectF = System.Drawing.RectangleF;
using DrawingStringFormat = System.Drawing.StringFormat;
using DrawingStringAlign = System.Drawing.StringAlignment;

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

        // ── Bill number fetched from getNewBillno API ─────────────────────────
        private string _currentBillNo = "";

        // Business info fetched from getSettings API — used in receipt header/footer
        private BusinessSettings _biz = new BusinessSettings();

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
            _ = LoadBusinessSettingsAsync();
            HideMenusByUser();
            ConnectToPort();

            Login_userText.Text = $"{GetGreeting()} {Username}";
        }

        #endregion

        #region HTTP Client — SSL bypass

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
                if (File.Exists(filePath)) return File.ReadAllText(filePath).Trim();
                throw new FileNotFoundException("Secret file not found.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name from secret file: {ex.Message}");
                return string.Empty;
            }
        }

        private void ImageLoad()
        {
            var imagePaths = new Dictionary<string, System.Windows.Controls.Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1", Swipe     }
            };

            foreach (var imageEntry in imagePaths)
            {
                string imagePath = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "images", $"{imageEntry.Key}.png");

                imageEntry.Value.Source = File.Exists(imagePath)
                    ? new BitmapImage(new Uri(imagePath))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
        }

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

        private async Task LogMessageAsync(string message)
            => await Dispatcher.InvokeAsync(() => Debug.WriteLine($"{DateTime.Now}: {message}"));

        #endregion

        #region Load Business Settings

        private async Task LoadBusinessSettingsAsync()
        {
            try
            {
                string domain = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domain)) return;

                using (var client = CreateHttpClient())
                {
                    var payload = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "action", "getSettings"                    },
                        { "userId", SessionManager.UserId.ToString() },
                        { "token",  SessionManager.Token             }
                    });

                    var httpResp = await client.PostAsync($"https://{domain}/index.php", payload);
                    if (!httpResp.IsSuccessStatusCode) return;

                    string json = await httpResp.Content.ReadAsStringAsync();
                    var resp = JsonConvert.DeserializeObject<SettingsApiResponse>(json);

                    if (resp?.Status == "success" && resp.Data != null)
                    {
                        _biz = new BusinessSettings
                        {
                            BusinessName = resp.Data.BusinessName ?? "",
                            Address = resp.Data.Address ?? "",
                            Phone = resp.Data.Phone ?? "",
                            GstNo = resp.Data.GstNo ?? "",
                            Currency = string.IsNullOrEmpty(resp.Data.Currency) ? "₹" : resp.Data.Currency,
                            ReceiptFooter = string.IsNullOrEmpty(resp.Data.ReceiptFooter)
                                                ? "Thank You | Visit Again..!"
                                                : resp.Data.ReceiptFooter
                        };
                        Debug.WriteLine($"[NewCard] Biz settings loaded: {_biz.BusinessName}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NewCard] LoadBusinessSettingsAsync: {ex.Message}");
            }
        }

        #endregion

        #region Load Bill Number (getNewBillno)

        // ─────────────────────────────────────────────────────────────────────
        // Fetch a fresh bill number from the server using action=getNewBillno.
        // Called right before the newcardDetails panel becomes visible so the
        // number is always current.
        // ─────────────────────────────────────────────────────────────────────
        private async Task LoadBillNoAsync()
        {
            try
            {
                string domain = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domain)) return;

                using (var client = CreateHttpClient())
                {
                    var payload = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "action", "getNewBillno"                   },
                        { "userId", SessionManager.UserId.ToString() },
                        { "token",  SessionManager.Token             }
                    });

                    var httpResp = await client.PostAsync($"https://{domain}/index.php", payload);
                    if (!httpResp.IsSuccessStatusCode) return;

                    string json = await httpResp.Content.ReadAsStringAsync();
                    var resp = JsonConvert.DeserializeObject<BillNoApiResponse>(json);

                    if (resp?.Status == "success" && !string.IsNullOrEmpty(resp.BillNo))
                    {
                        _currentBillNo = resp.BillNo;
                        Dispatcher.Invoke(() =>
                        {
                            newcard_billno.Text = _currentBillNo;
                        });
                        Debug.WriteLine($"[NewCard] Bill No loaded: {_currentBillNo}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NewCard] LoadBillNoAsync: {ex.Message}");
            }
        }

        #endregion

        #region Serial Port Methods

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

        private void SetPortStatus(bool isConnected)
        {
            Dispatcher.Invoke(() =>
            {
                var color = isConnected ? Colors.Green : Colors.Red;
                portstatus.Background = new SolidColorBrush(color);
                lblStatus.Foreground = new SolidColorBrush(color);
            });
        }

        private DateTime _lastScanTime = DateTime.MinValue;
        private string _lastUID = "";

        private async void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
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

        private void ProcessUID(string uid)
        {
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
                        // ── New card — fetch bill number before showing the panel ──
                        await LoadBillNoAsync();

                        Dispatcher.Invoke(() =>
                        {
                            lblStatus.Content = "Scanned Successfully";
                            lblStatus.Foreground = Brushes.Blue;
                            btnSubmit.IsEnabled = true;
                        });

                        await Task.Delay(1500);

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
                    }
                }
            });
        }

        private async Task<CheckCardResponse> CheckUIDViaLiveAPI(string uid)
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                var formData = new Dictionary<string, string>
                {
                    { "action", "checkCard"                      },
                    { "uid",    uid                              },
                    { "token",  SessionManager.Token             },
                    { "userId", SessionManager.UserId.ToString() }
                };

                using (var client = CreateHttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domainName}/index.php",
                        new FormUrlEncodedContent(formData));

                    string json = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<CheckCardResponse>(json);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                return null;
            }
        }

        private void ClosePort()
        {
            try
            {
                if (_serialPort != null)
                {
                    _serialPort.DataReceived -= SerialPort_DataReceived;
                    if (_serialPort.IsOpen) _serialPort.Close();
                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ClosePort Error: {ex.Message}");
            }
        }

        private void EnsurePortConnected()
        {
            try
            {
                if (_serialPort == null || !_serialPort.IsOpen)
                {
                    ConnectToPort();
                    return;
                }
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

        #region Plan Management

        private async Task LoadPlanDetailsAsync()
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                { await LogMessageAsync("Domain name is missing."); return; }

                using (var client = CreateHttpClient())
                {
                    var postData = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("action", "getPlans"),
                        new KeyValuePair<string, string>("userId", SessionManager.UserId.ToString()),
                        new KeyValuePair<string, string>("token",  SessionManager.Token)
                    });

                    var response = await client.PostAsync($"https://{domainName}/index.php", postData);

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
            if (plans.Count > 0) Toggle500.Content = $"{plans[0].recharge_points}";
            if (plans.Count > 1) Toggle1000.Content = $"{plans[1].recharge_points}";
            if (plans.Count > 2) Toggle1500.Content = $"{plans[2].recharge_points}";
            if (plans.Count > 3) Toggle2000.Content = $"{plans[3].recharge_points}";
        }

        private void ToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            var currentButton = sender as ToggleButton;
            foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                if (button != currentButton) button.IsChecked = false;

            if (currentButton?.IsChecked == true)
            {
                selectedPlanId = GetPlanIdFromContent(currentButton.Content.ToString());
                txtCustomRecharge.Text = string.Empty;
            }
        }

        private void CustomRecharge_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtCustomRecharge.Text))
            {
                foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                    button.IsChecked = false;
                selectedPlanId = null;
            }
        }

        private string GetPlanIdFromContent(string content)
        {
            var selectedPlan = plans?.FirstOrDefault(p => p.recharge_points == int.Parse(content));
            return selectedPlan?.PlanId;
        }

        #endregion

        #region Input Validation

        private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
            => e.Handled = !_digitsOnly.IsMatch(e.Text);

        private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(DataFormats.Text))
            {
                string text = e.DataObject.GetData(DataFormats.Text) as string;
                if (!_digitsOnly.IsMatch(text)) e.CancelCommand();
            }
            else e.CancelCommand();
        }

        private void Contact_PreviewTextInput(object sender, TextCompositionEventArgs e)
            => e.Handled = !e.Text.All(char.IsDigit);

        private void Contact_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space) e.Handled = true;
        }

        private void Contact_LostFocus(object sender, RoutedEventArgs e) => ValidateContact();

        private void ValidateContact()
        {
            if (string.IsNullOrWhiteSpace(contact.Text))
            { MessageBox.Show("Contact number is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (contact.Text.Length != 10)
            { MessageBox.Show("Contact number must be exactly 10 digits.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!contact.Text.All(char.IsDigit))
            { MessageBox.Show("Contact number can contain digits only.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }

        private bool IsValidEmail(string email)
        {
            var emailPattern = @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$";
            return Regex.IsMatch(email, emailPattern);
        }

        #endregion

        #region Form Submission

        private async void SubmitForm(object sender, RoutedEventArgs e)
        {
            Button loginButton = sender as Button;
            if (loginButton != null) loginButton.IsEnabled = false;

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, args) => { if (loginButton != null) loginButton.IsEnabled = true; timer.Stop(); };
            timer.Start();

            if (string.IsNullOrEmpty(card_owner_name.Text.Trim()) || card_owner_name.Text.Any(char.IsDigit))
            { MessageBox.Show("Card owner name is required and cannot contain numbers.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            if (string.IsNullOrEmpty(contact.Text.Trim()) || contact.Text.Length != 10 || !contact.Text.All(char.IsDigit))
            { MessageBox.Show("Valid contact number is required (10 digits).", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            if (!string.IsNullOrWhiteSpace(email.Text.Trim()) && !IsValidEmail(email.Text.Trim()))
            { MessageBox.Show("Please enter a valid email address.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            string customRecharge = txtCustomRecharge.Text.Trim();

            string planIdToSend = (!string.IsNullOrWhiteSpace(customRecharge) && int.TryParse(customRecharge, out int amt) && amt > 0)
                ? "CR"
                : (selectedPlanId ?? "");

            string paymentMode = (paymentModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";

            if (string.IsNullOrEmpty(selectedPlanId) && string.IsNullOrEmpty(customRecharge))
            { MessageBox.Show("Please select a recharge plan or enter a custom recharge amount.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

            if (!string.IsNullOrEmpty(customRecharge))
            {
                if (!int.TryParse(customRecharge, out int amount) || amount <= 0)
                { MessageBox.Show("Please enter a valid custom recharge amount.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            }

            if (string.IsNullOrEmpty(paymentMode))
            { MessageBox.Show("Please select payment mode.", "Validation Error"); return; }

            var formData = new Dictionary<string, string>
            {
                { "action",         "register"                           },
                { "token",          SessionManager.Token                 },
                { "userId",         SessionManager.UserId.ToString()     },
                { "uid",            card_uid.Text.Trim()                 },
                { "name",           card_owner_name.Text.Trim()          },
                { "contact",        contact.Text.Trim()                  },
                { "email",          email.Text.Trim()                    },
                { "planId",         planIdToSend                         },
                { "customRecharge", customRecharge                       },
                { "payment_mode",   paymentMode                          }
            };

            ClosePort();
            await SubmitFormDataAsync(formData);
        }

        private async Task SubmitFormDataAsync(Dictionary<string, string> formData)
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                { await LogMessageAsync("Domain name is missing."); return; }

                using (var client = CreateHttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domainName}/index.php",
                        new FormUrlEncodedContent(formData));

                    if (response.IsSuccessStatusCode)
                    {
                        string responseString = await response.Content.ReadAsStringAsync();
                        var result = JsonConvert.DeserializeObject<RegisterCardResponse>(responseString);

                        if (result.status == "success")
                        {
                            MessageBox.Show(
                                $"Card Registered!\n\nUID: {result.data.uid}\nPoints: {result.data.totalPoints}",
                                "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                            // ── Use the pre-fetched bill number for the receipt ────
                            string billNoForReceipt = !string.IsNullOrEmpty(_currentBillNo)
                                ? _currentBillNo
                                : result.data.uid;   // fallback to UID if bill number missing

                            string amountForReceipt = formData.ContainsKey("customRecharge") && !string.IsNullOrEmpty(formData["customRecharge"])
                                ? formData["customRecharge"]
                                : GetAmountFromPlanId(formData["planId"]);

                            PrintNewCardReceipt(
                                customerName: card_owner_name.Text.Trim(),
                                uid: result.data.uid,
                                billNo: billNoForReceipt,
                                amount: amountForReceipt,
                                rechargePoints: result.data.rechargePoints,
                                bonusPoints: result.data.bonusPoints,
                                totalPoints: result.data.totalPoints,
                                paymentMode: formData["payment_mode"]);

                            var mainWindow = new MainWindow(Username, Role);
                            mainWindow.Show();
                            this.Close();
                        }
                        else
                        {
                            MessageBox.Show(result.message, "Error");
                        }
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

        private string GetAmountFromPlanId(string planId)
        {
            var plan = plans?.FirstOrDefault(p => p.PlanId == planId);
            return plan != null ? plan.recharge_points.ToString() : "0";
        }

        private void ResetForm(object sender, RoutedEventArgs e)
        {
            card_owner_name.Text = "";
            contact.Text = "";
            email.Text = "";
            txtCustomRecharge.Text = "";
            paymentModeCombo.SelectedIndex = 0;

            foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                button.IsChecked = false;
            selectedPlanId = null;
        }

        #endregion

        #region Print Receipt

        private void PrintNewCardReceipt(
            string customerName,
            string uid,
            string billNo,
            string amount,
            int rechargePoints,
            int bonusPoints,
            int totalPoints,
            string paymentMode)
        {
            try
            {
                PrinterConfig cfg = PrinterManager.LoadPrinterConfig();

                if (string.IsNullOrWhiteSpace(cfg.PrinterName))
                {
                    MessageBox.Show("Printer not configured. Please set a printer in Settings.",
                        "Print", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                MessageBoxResult ask = MessageBox.Show(
                    "Do you want to print the receipt?",
                    "Print Receipt",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (ask != MessageBoxResult.Yes) return;

                PrintDocument pd = new PrintDocument();
                pd.PrinterSettings.PrinterName = cfg.PrinterName;

                pd.PrintPage += (sender, e) =>
                {
                    var g = e.Graphics;

                    var fBizName = new DrawingFont("Arial", 11, DrawingFontStyle.Bold);
                    var fBold = new DrawingFont("Arial", 9, DrawingFontStyle.Bold);
                    var fBody = new DrawingFont("Arial", 8, DrawingFontStyle.Regular);
                    var fSmall = new DrawingFont("Arial", 7, DrawingFontStyle.Regular);
                    var fGrand = new DrawingFont("Arial", 10, DrawingFontStyle.Bold);

                    float pageW = e.PageBounds.Width;
                    float left = 10f;
                    float right = pageW - 10f;
                    float colW = right - left;
                    float y = 10f;
                    float lh = 14f;
                    float lhs = 12f;

                    var sfC = new DrawingStringFormat { Alignment = DrawingStringAlign.Center };
                    var sfR = new DrawingStringFormat { Alignment = DrawingStringAlign.Far };
                    var sfL = new DrawingStringFormat { Alignment = DrawingStringAlign.Near };

                    void Line(float yy)
                    {
                        using (var p = new DrawingPen(DrawingColor.Black, 0.5f))
                            g.DrawLine(p, left, yy, right, yy);
                    }
                    void Centre(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh + 4), sfC);
                    void Left(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, left, y);
                    void Right(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh), sfR);

                    // HEADER
                    if (!string.IsNullOrEmpty(_biz.BusinessName))
                    { Centre(_biz.BusinessName.ToUpper(), fBizName); y += lh + 2; }

                    if (!string.IsNullOrEmpty(_biz.Address))
                    {
                        var sz = g.MeasureString(_biz.Address, fSmall, (int)colW);
                        g.DrawString(_biz.Address, fSmall, DrawingBrushes.Black,
                                     new DrawingRectF(left, y, colW, sz.Height + 4), sfC);
                        y += sz.Height + 2;
                    }

                    if (!string.IsNullOrEmpty(_biz.Phone))
                    { Centre("PH : " + _biz.Phone, fSmall); y += lhs; }

                    if (!string.IsNullOrEmpty(_biz.GstNo))
                    { Centre("GSTIN : " + _biz.GstNo, fSmall); y += lhs; }

                    y += 4; Line(y); y += 6;

                    // NAME
                    Left("Name:  " + customerName, fBody);
                    y += lh + 2;
                    Line(y); y += 6;

                    // DATE / BILL NO / CASHIER
                    Left("Date: " + DateTime.Now.ToString("dd/MM/yy   HH:mm"), fBody);
                    Right("Bill No.: " + billNo, fBody);     // ← pre-fetched bill number
                    y += lh;

                    Left("Cashier: " + Username, fBody);
                    y += lh + 2;
                    Line(y); y += 6;

                    // COLUMN HEADERS
                    float cItem = left;
                    float cQty = left + colW * 0.44f;
                    float cPrice = left + colW * 0.60f;
                    float cAmt = left + colW * 0.78f;

                    g.DrawString("Item", fBold, DrawingBrushes.Black, cItem, y);
                    g.DrawString("Qty", fBold, DrawingBrushes.Black, cQty, y);
                    g.DrawString("Price", fBold, DrawingBrushes.Black, cPrice, y);
                    g.DrawString("Amount", fBold, DrawingBrushes.Black, cAmt, y);
                    y += lh + 2;
                    Line(y); y += 6;

                    // LINE ITEM
                    string cur = string.IsNullOrEmpty(_biz.Currency) ? "₹" : _biz.Currency;
                    string amtDisp = cur + amount;

                    g.DrawString("New Card", fBody, DrawingBrushes.Black, cItem, y);
                    g.DrawString("1", fBody, DrawingBrushes.Black, cQty, y);
                    g.DrawString(amtDisp, fBody, DrawingBrushes.Black, cPrice, y);
                    g.DrawString(amtDisp, fBody, DrawingBrushes.Black, cAmt, y);
                    y += lh + 2;
                    Line(y); y += 6;

                    // POINTS BREAKDOWN
                    Left($"Recharge Points : {rechargePoints}", fBody); y += lh;
                    Left($"Bonus Points    : {bonusPoints}", fBody); y += lh;
                    Left($"Total Points    : {totalPoints}", fBold); y += lh + 2;
                    Line(y); y += 6;

                    // TOTALS
                    g.DrawString("Total Qty: 1", fBody, DrawingBrushes.Black, left, y);

                    float rBlockW = colW * 0.55f;
                    float rBlockX = right - rBlockW;

                    //g.DrawString("Sub", fBody, DrawingBrushes.Black, new DrawingRectF(rBlockX, y, rBlockW, lhs), sfR);
                    y += lhs - 1;
                    g.DrawString("Total     " + amtDisp, fBody, DrawingBrushes.Black, new DrawingRectF(rBlockX, y, rBlockW, lhs), sfR);
                    y += lh + 4;
                    Line(y); y += 6;

                    // GRAND TOTAL
                    g.DrawString("Grand Total  " + amtDisp, fGrand, DrawingBrushes.Black,
                                 new DrawingRectF(left, y, colW, lh + 2), sfR);
                    y += lh + 6;

                    Left("Paid via " + paymentMode, fBody);
                    y += lh + 4;
                    Line(y); y += 6;

                    // FOOTER
                    string footer = string.IsNullOrEmpty(_biz.ReceiptFooter)
                        ? "Thank You | Visit Again..!"
                        : _biz.ReceiptFooter;
                    Centre(footer, fBody);

                    fBizName.Dispose(); fBold.Dispose(); fBody.Dispose();
                    fSmall.Dispose(); fGrand.Dispose();
                };

                pd.Print();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Print Error: " + ex.Message);
            }
        }

        #endregion

        #region Navigation Methods

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) this.DragMove();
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

        private void RouteToRecharge(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new Recharge(Username, Role));
        }

        private void RouteToGameInfo(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new GameInfo(Username, Role));
        }
        private void RouteToGameRefund(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new GameRefund(Username, Role));
        }

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new PaymentDetails(Username, Role));
        }

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new PremiumCustomers(Username, Role));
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

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new Login());
        }

        private void NavigateTo(Func<Window> factory)
        {
            try { Window w = factory(); this.Close(); w.Show(); }
            catch (Exception ex)
            { MessageBox.Show(ex.Message, "Navigation Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void BackToScanner_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                card_uid.Text = "";
                card_owner_name.Text = "";
                contact.Text = "";
                email.Text = "";
                txtCustomRecharge.Text = "";
                newcard_billno.Text = "";         // clear the bill number display
                paymentModeCombo.SelectedIndex = 0;

                foreach (var button in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                    button.IsChecked = false;
                selectedPlanId = null;

                card_owner_name.IsEnabled = true;
                contact.IsEnabled = true;

                _rfidBuffer.Clear();
                _lastUID = "";
                _lastScanTime = DateTime.MinValue;
                Card_UID = null;
                _currentBillNo = "";                // clear cached bill number

                lblStatus.Content = "Scan The Card..";
                lblStatus.Foreground = Brushes.White;
                btnSubmit.IsEnabled = false;

                newcardDetails.Visibility = Visibility.Hidden;
                rrdevice.Visibility = Visibility.Visible;

                EnsurePortConnected();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        #endregion

        #region HTTP Listener Helper

        private async Task RespondWithJson(HttpListenerResponse response, int statusCode, object responseObject)
        {
            response.StatusCode = statusCode;
            response.ContentType = "application/json";
            var json = JsonConvert.SerializeObject(responseObject);
            byte[] buf = Encoding.UTF8.GetBytes(json);
            await response.OutputStream.WriteAsync(buf, 0, buf.Length);
            response.OutputStream.Close();
        }

        #endregion

        #region Models

        public class ApiResponse
        {
            public string Status { get; set; }
            public string Message { get; set; }
            public List<Plan> Data { get; set; }
        }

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

        // ── getNewBillno response model ───────────────────────────────────────
        public class BillNoApiResponse
        {
            [JsonProperty("status")] public string Status { get; set; }
            [JsonProperty("bill_no")] public string BillNo { get; set; }
        }

        // ── getSettings response models ───────────────────────────────────────
        public class SettingsApiResponse
        {
            [JsonProperty("status")] public string Status { get; set; }
            [JsonProperty("message")] public string Message { get; set; }
            [JsonProperty("data")] public SettingsData Data { get; set; }
        }

        public class SettingsData
        {
            [JsonProperty("business_name")] public string BusinessName { get; set; }
            [JsonProperty("address")] public string Address { get; set; }
            [JsonProperty("phone")] public string Phone { get; set; }
            [JsonProperty("gst_no")] public string GstNo { get; set; }
            [JsonProperty("receipt_footer")] public string ReceiptFooter { get; set; }
            [JsonProperty("currency")] public string Currency { get; set; }
            [JsonProperty("printer_type")] public string PrinterType { get; set; }
            [JsonProperty("paper_size")] public string PaperSize { get; set; }
            [JsonProperty("allow_cash")] public int AllowCash { get; set; }
            [JsonProperty("allow_online")] public int AllowOnline { get; set; }
        }

        private class BusinessSettings
        {
            public string BusinessName { get; set; } = "";
            public string Address { get; set; } = "";
            public string Phone { get; set; } = "";
            public string GstNo { get; set; } = "";
            public string Currency { get; set; } = "₹";
            public string ReceiptFooter { get; set; } = "Thank You | Visit Again..!";
        }

        #endregion
    }
}