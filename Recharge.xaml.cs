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
    /// Interaction logic for Recharge.xaml
    /// </summary>
    public partial class Recharge : Window
    {
        // ─────────────────────────────────────────────
        // Fields
        // ─────────────────────────────────────────────
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

        private string Username;
        private string Role;

        private SerialPort _serialPort;
        private StringBuilder _rfidBuffer = new StringBuilder();

        private List<Plan> plans;
        private string selectedPlanId;
        private string selectedPaymentType;   // "Cash" | "Online"
        private bool _isProcessingUID = false;

        // ── Bill number fetched from getBillNo API ────────────────────────────
        private string _currentBillNo = "";

        // Business info fetched from getSettings API — populated at startup, used in receipt
        private BusinessSettings _biz = new BusinessSettings();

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

            Login_userText.Text = $"{GetGreeting()} {Username}";
            DataContext = this;

            loadImage();
            _ = LoadPlanDetailsAsync();
            _ = LoadBusinessSettingsAsync();   // fetch biz info for receipt header/footer
            GetDomainNameFromFile();
            HideMenusByUser();
            ConnectToPort();
        }

        // ─────────────────────────────────────────────
        // HTTP Client — SSL bypass (same pattern as Settings.cs)
        // ─────────────────────────────────────────────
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

        // ─────────────────────────────────────────────
        // Greeting Helper
        // ─────────────────────────────────────────────
        private string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        // ─────────────────────────────────────────────
        // Load Business Settings from getSettings API
        // ─────────────────────────────────────────────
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
                        Debug.WriteLine($"[Recharge] Biz settings loaded: {_biz.BusinessName}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Recharge] LoadBusinessSettingsAsync: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────
        // Fetch Bill Number (getBillNo action)
        // Called once the card is successfully scanned and
        // the newcardDetails panel is about to become visible.
        // ─────────────────────────────────────────────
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
                        { "action", "getBillNo"                      },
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
                            card_billno.Content = _currentBillNo;
                        });
                        Debug.WriteLine($"[Recharge] Bill No loaded: {_currentBillNo}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Recharge] LoadBillNoAsync: {ex.Message}");
            }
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
                if (newlineIndex < 0) return;

                string uid = raw.Substring(0, newlineIndex).Trim();
                _rfidBuffer.Clear();

                if (string.IsNullOrEmpty(uid)) return;

                Debug.WriteLine("🎯 UID: " + uid);
                Dispatcher.Invoke(() => ProcessUID(uid));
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
                bool uidExists = await CheckUIDViaLiveAPI(uid);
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
                if (string.IsNullOrEmpty(domainName)) { MessageBox.Show("❌ Domain missing"); return false; }

                var formData = new Dictionary<string, string>
                {
                    { "action", "checkRechargeCard"              },
                    { "uid",    uid                              },
                    { "token",  SessionManager.Token             },
                    { "userId", SessionManager.UserId.ToString() }
                };

                using (var client = CreateHttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domainName}/index.php",
                        new FormUrlEncodedContent(formData));

                    if (!response.IsSuccessStatusCode)
                    { MessageBox.Show("❌ API HTTP Error: " + response.StatusCode); return false; }

                    string responseData = await response.Content.ReadAsStringAsync();
                    dynamic json = JsonConvert.DeserializeObject(responseData);
                    string status = Convert.ToString(json.status);

                    if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
                    { MessageBox.Show("❌ API Status Failed"); return false; }

                    bool exists = Convert.ToBoolean(json.data.exists);
                    if (!exists) return false;

                    card_username.Content = Convert.ToString(json.data.data.candName);
                    card_uid.Content = Convert.ToString(json.data.data.uid);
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
                lblStatus.Content = "Card does not exist";
                lblStatus.Foreground = new SolidColorBrush(Colors.Red);

                rrdevice.Visibility = Visibility.Visible;
                newcardDetails.Visibility = Visibility.Collapsed;

                // Reset values
                card_uid.Content = "";
                card_username.Content = "";
                card_billno.Content = "";

                // Wait for 2 seconds
                await Task.Delay(2000);

                // Change message
                lblStatus.Content = "Try another card...";
                lblStatus.Foreground = new SolidColorBrush(Colors.White);

                return;
            }

            // ── Fetch a fresh bill number before showing the panel ────────────
            await LoadBillNoAsync();

            // Success
            lblStatus.Content = "Scanned Successfully";
            lblStatus.Foreground = new SolidColorBrush(Colors.LimeGreen);

            await Task.Delay(1200);

            rrdevice.Visibility = Visibility.Collapsed;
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
            foreach (var btn in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                if (btn != current) btn.IsChecked = false;

            if (current?.IsChecked == true)
            {
                selectedPlanId = GetPlanIdFromContent(current.Content.ToString());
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
                if (btn != current) btn.IsChecked = false;

            if (current?.IsChecked == true)
                selectedPaymentType = current.Content.ToString() == "CASH" ? "Cash" : "Online";
        }

        // ─────────────────────────────────────────────
        // Plan Loading from API
        // ─────────────────────────────────────────────
        private async Task LoadPlanDetailsAsync()
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName)) { await LogMessageAsync("Domain name is missing."); return; }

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
                            MessageBox.Show("Failed to fetch plan details.", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    else
                    {
                        MessageBox.Show("Error: Unable to fetch data from the API.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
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

            if (customValue > 0 && string.IsNullOrEmpty(selectedPlanId))
                selectedPlanId = "CR";

            if (string.IsNullOrEmpty(selectedPlanId))
            { MessageBox.Show("Select a plan or enter custom amount"); return; }

            if (selectedPlanId == "CR" && customValue <= 0)
            { MessageBox.Show("Enter valid custom recharge amount"); return; }

            if (string.IsNullOrEmpty(selectedPaymentType))
            { MessageBox.Show("Select payment type"); return; }

            var formData = new Dictionary<string, string>
            {
                { "action",       "recharge"                              },
                { "uid",          card_uid.Content.ToString().Trim()      },
                { "token",        SessionManager.Token                    },
                { "userId",       SessionManager.UserId.ToString()        },
                { "payment_mode", selectedPaymentType.ToLower()           }
            };

            if (selectedPlanId != "CR")
                formData.Add("planId", selectedPlanId);
            else
            {
                formData.Add("planId", "CR");
                formData.Add("customRecharge", customValue.ToString());
            }

            foreach (var item in formData)
                Debug.WriteLine($"{item.Key}: {item.Value}");

            Button submitButton = sender as Button;
            if (submitButton != null) submitButton.IsEnabled = false;

            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, args) => { if (submitButton != null) submitButton.IsEnabled = true; timer.Stop(); };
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
                { await LogMessageAsync("Domain name is missing or invalid."); return; }

                using (var client = CreateHttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domainName}/index.php",
                        new FormUrlEncodedContent(formData));

                    if (response.IsSuccessStatusCode)
                    {
                        string responseString = await response.Content.ReadAsStringAsync();
                        dynamic jsonResponse = JsonConvert.DeserializeObject(responseString);
                        string message = jsonResponse.message.ToString();

                        MessageBox.Show(message, "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                        string customerName = card_username.Content.ToString();
                        string uid = card_uid.Content.ToString();

                        // ── Use the pre-fetched bill number for the receipt ────
                        string billNo = !string.IsNullOrEmpty(_currentBillNo)
                            ? _currentBillNo
                            : (jsonResponse.data?.bill_no != null
                                ? jsonResponse.data.bill_no.ToString()
                                : "N/A");

                        string amount = "";

                        if (formData.ContainsKey("customRecharge"))
                        {
                            amount = formData["customRecharge"];
                        }
                        else
                        {
                            var selectedPlan = plans.FirstOrDefault(p => p.PlanId == selectedPlanId);

                            if (selectedPlan != null)
                                amount = selectedPlan.RechargePoints.ToString();
                        }

                        PrintRechargeReceipt(customerName, billNo, amount, selectedPaymentType);

                        var mainWindow = new MainWindow(Username, Role);
                        mainWindow.Show();
                        this.Close();
                    }
                    else
                    {
                        MessageBox.Show("Failed to submit form.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // PRINT RECEIPT
        // ─────────────────────────────────────────────────────────────────────
        private void PrintRechargeReceipt(string customerName, string billNo, string amount, string paymentMode)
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

                if (ask != MessageBoxResult.Yes)
                    return;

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
                    {
                        g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh + 4), sfC);
                    }
                    void Left(string t, DrawingFont f) => g.DrawString(t, f, DrawingBrushes.Black, left, y);
                    void Right(string t, DrawingFont f) => g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh), sfR);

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
                    Right("Bill No.: " + billNo, fBody);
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

                    g.DrawString("Recharge", fBody, DrawingBrushes.Black, cItem, y);
                    g.DrawString("1", fBody, DrawingBrushes.Black, cQty, y);
                    g.DrawString(amtDisp, fBody, DrawingBrushes.Black, cPrice, y);
                    g.DrawString(amtDisp, fBody, DrawingBrushes.Black, cAmt, y);
                    y += lh + 2;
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
        private void RouteToGameRefund(object ssender, RoutedEventArgs e)
        {
            ClosePort();
            NavigateTo(() => new GameRefund(Username, Role));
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

        private void NavigateTo(Func<Window> factory)
        {
            try { Window w = factory(); this.Close(); w.Show(); }
            catch (Exception ex)
            { MessageBox.Show(ex.Message, "Navigation Error", MessageBoxButton.OK, MessageBoxImage.Error); }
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
            var imagePaths = new Dictionary<string, System.Windows.Controls.Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1", Swipe     }
            };

            foreach (var entry in imagePaths)
            {
                string path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "images", $"{entry.Key}.png");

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
                if (File.Exists(filePath)) return File.ReadAllText(filePath).Trim();
                throw new FileNotFoundException("Secret file not found.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name: {ex.Message}");
                return string.Empty;
            }
        }

        private async Task LogMessageAsync(string message)
            => await Dispatcher.InvokeAsync(() => Debug.WriteLine($"{DateTime.Now}: {message}"));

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
            if (e.ChangedButton == MouseButton.Left) this.DragMove();
        }

        private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb && !string.IsNullOrWhiteSpace(tb.Text))
            {
                foreach (var btn in new[] { Toggle500, Toggle1000, Toggle1500, Toggle2000 })
                    btn.IsChecked = false;
                selectedPlanId = "CR";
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
            [JsonProperty("id")] public int Id { get; set; }
            [JsonProperty("planId")] public string PlanId { get; set; }
            [JsonProperty("planName")] public string PlanName { get; set; }
            [JsonProperty("recharge_points")] public int RechargePoints { get; set; }
            [JsonProperty("new_card_bonus")] public int NewCardBonus { get; set; }
            [JsonProperty("recharge_bonus")] public int RechargeBonus { get; set; }
            [JsonProperty("amount")] public string Amount { get; set; }
        }

        // ── getBillNo response model ──────────────────────────────────────────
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
    }
}