using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using DrawingBrushes = System.Drawing.Brushes;
using DrawingColor = System.Drawing.Color;
using DrawingFont = System.Drawing.Font;
using DrawingFontStyle = System.Drawing.FontStyle;
using DrawingPen = System.Drawing.Pen;
using DrawingRectF = System.Drawing.RectangleF;
using DrawingStringAlign = System.Drawing.StringAlignment;
using DrawingStringFormat = System.Drawing.StringFormat;

namespace arcadeAdminPanel
{
    public partial class Bills : Window
    {
        // ─── Fields ──────────────────────────────────────────────────────────────
        private List<BillRecord> allData = new List<BillRecord>();
        private int currentPage = 1;
        private const int ItemsPerPage = 10;

        private string Username;
        private string Role;

        private BusinessSettings _biz = new BusinessSettings();

        // ─── Constructor ─────────────────────────────────────────────────────────
        public Bills(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            Login_userText.Text = $"{GetGreeting()}, {Username}";
            ImageLoad();
            _ = LoadBusinessSettingsAsync();
            FetchData();
        }

        // ─── HTTP Client ─────────────────────────────────────────────────────────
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

        // ─── Helpers ─────────────────────────────────────────────────────────────
        private string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        private string GetDomain()
        {
            string path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Secret file not found.");
                return File.ReadAllText(path).Trim();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain: {ex.Message}");
                return string.Empty;
            }
        }

        private void ImageLoad()
        {
            string logo = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
            LogoImage.Source = File.Exists(logo)
                ? new BitmapImage(new Uri(logo))
                : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
        }

        // ─── Load Business Settings ───────────────────────────────────────────────
        private async Task LoadBusinessSettingsAsync()
        {
            try
            {
                string domain = GetDomain();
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
                    }
                }
            }
            catch { /* silent — biz defaults are safe */ }
        }

        // ─── API Fetch ───────────────────────────────────────────────────────────
        private async void FetchData()
        {
            string domain = GetDomain();
            if (string.IsNullOrEmpty(domain)) return;

            string fromDate = fromDatePicker.SelectedDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            string toDate = toDatePicker.SelectedDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            string searchText = SearchTextBox.Text.Trim();

            var form = new Dictionary<string, string>
            {
                { "action", "getAllRecharges"               },
                { "token",  SessionManager.Token           },
                { "userId", SessionManager.UserId.ToString() }
            };

            if (!string.IsNullOrEmpty(fromDate)) form["startDate"] = fromDate;
            if (!string.IsNullOrEmpty(toDate)) form["endDate"] = toDate;
            if (!string.IsNullOrEmpty(searchText)) form["search"] = searchText;

            try
            {
                using (var client = CreateHttpClient())
                {
                    var response = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(form));

                    response.EnsureSuccessStatusCode();

                    string body = await response.Content.ReadAsStringAsync();

                    if (string.IsNullOrWhiteSpace(body))
                    {
                        MessageBox.Show("API returned an empty response.");
                        return;
                    }

                    var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var api = System.Text.Json.JsonSerializer.Deserialize<ApiResponse>(body, opts);

                    // ✅ FIX: data is an object { count, recharges:[...] }, not a bare list
                    if (api?.status == "success" && api.data?.recharges != null)
                    {
                        allData = api.data.recharges;
                        currentPage = 1;
                        UpdateTable();

                        if (allData.Count == 0)
                        {
                            MessageBox.Show("No Bills Found.", "Bills",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    else
                    {
                        MessageBox.Show($"API Error — Status: {api?.status}, Message: {api?.message}");
                    }
                }
            }
            catch (System.Text.Json.JsonException ex)
            {
                MessageBox.Show($"JSON parse error: {ex.Message}");
            }
            catch (HttpRequestException ex)
            {
                MessageBox.Show($"HTTP error: {ex.Message}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected error: {ex.Message}");
            }
        }

        // ─── Table / Pagination ──────────────────────────────────────────────────
        private void UpdateTable()
        {
            BillsTable.ItemsSource = null;

            if (allData.Count == 0)
            {
                RecordCountText.Text = "No records found";
                PageInfoText.Text = "Page 0 / 0";
                return;
            }

            int totalPages = (int)Math.Ceiling(allData.Count / (double)ItemsPerPage);
            if (currentPage > totalPages) currentPage = totalPages;

            int start = (currentPage - 1) * ItemsPerPage;
            int count = Math.Min(ItemsPerPage, allData.Count - start);

            BillsTable.ItemsSource = allData
                .GetRange(start, count)
                .Select((d, i) => new BillRow
                {
                    SNo = start + i + 1,
                    BillNo = d.bill_no ?? "—",
                    CandName = d.candName ?? "—",
                    UID = d.UID ?? "—",
                    ContactNo = d.contactNo ?? "—",
                    RechargeType = d.rechargeType ?? "—",
                    PlanId = d.planId ?? "—",
                    PaymentMode = d.payment_mode ?? "—",
                    RcPoints = d.rcPoints,
                    BonusPoints = d.bonusPoints,
                    TotalPoints = d.totalPoints,
                    RechargeDate = d.rechargeDate ?? "—"
                })
                .ToList();

            PageInfoText.Text = $"Page {currentPage} / {totalPages}";
            RecordCountText.Text = $"{allData.Count} record{(allData.Count == 1 ? "" : "s")} found";
        }

        private void PreviousPage(object sender, RoutedEventArgs e)
        {
            if (currentPage <= 1) return;
            currentPage--;
            UpdateTable();
        }

        private void NextPage(object sender, RoutedEventArgs e)
        {
            int total = (int)Math.Ceiling(allData.Count / (double)ItemsPerPage);
            if (currentPage >= total) return;
            currentPage++;
            UpdateTable();
        }

        // ─── Button Handlers ─────────────────────────────────────────────────────
        private void FindButton_Click(object sender, RoutedEventArgs e) => FetchData();

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            fromDatePicker.SelectedDate = DateTime.Now;
            toDatePicker.SelectedDate = DateTime.Now;
            SearchTextBox.Text = string.Empty;
            FetchData();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
            => Navigate(() => new MainWindow(Username, Role));

        // ─── Print Receipt ────────────────────────────────────────────────────────
        private void PrintReceiptButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is BillRow row)
                PrintBillReceipt(row);
        }

        private void PrintBillReceipt(BillRow row)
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
                    $"Print receipt for Bill No: {row.BillNo}?",
                    "Print Receipt",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (ask != MessageBoxResult.Yes) return;

                PrintDocument pd = new PrintDocument();
                pd.PrinterSettings.PrinterName = cfg.PrinterName;

                pd.PrintPage += (s, e) =>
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

                    string cur = string.IsNullOrEmpty(_biz.Currency) ? "₹" : _biz.Currency;
                    string amt = cur + row.RcPoints?.ToString();   // RC Points IS the amount

                    var sfC = new DrawingStringFormat { Alignment = DrawingStringAlign.Center };
                    var sfR = new DrawingStringFormat { Alignment = DrawingStringAlign.Far };

                    void Line(float yy)
                    {
                        using (var p = new DrawingPen(DrawingColor.Black, 0.5f))
                            g.DrawLine(p, left, yy, right, yy);
                    }
                    void Centre(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh + 4), sfC);
                    void Left2(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, left, y);
                    void Right2(string t, DrawingFont f)
                        => g.DrawString(t, f, DrawingBrushes.Black, new DrawingRectF(left, y, colW, lh), sfR);

                    // ── HEADER ──────────────────────────────────────────────────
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

                    // ── CUSTOMER NAME ────────────────────────────────────────────
                    Left2("Name: " + row.CandName, fBody); y += lh + 2;
                    Line(y); y += 6;

                    // ── DATE + BILL NO on same line / CASHIER ────────────────────
                    Left2("Date: " + DateTime.Now.ToString("dd-MM-yy  HH:mm"), fBody);
                    Right2("Bill No.: " + row.BillNo, fBody);
                    y += lh;
                    Left2("Cashier: " + Username, fBody); y += lh + 2;
                    Line(y); y += 6;

                    // ── COLUMN HEADERS ───────────────────────────────────────────
                    float cItem = left;
                    float cQty = left + colW * 0.44f;
                    float cPrice = left + colW * 0.60f;
                    float cAmt = left + colW * 0.78f;

                    g.DrawString("Item", fBold, DrawingBrushes.Black, cItem, y);
                    g.DrawString("Qty", fBold, DrawingBrushes.Black, cQty, y);
                    g.DrawString("Price", fBold, DrawingBrushes.Black, cPrice, y);
                    g.DrawString("Amount", fBold, DrawingBrushes.Black, cAmt, y);
                    y += lh + 2; Line(y); y += 6;

                    // ── LINE ITEM (Price = Amount = RcPoints) ────────────────────
                    g.DrawString(row.RechargeType, fBody, DrawingBrushes.Black, cItem, y);
                    g.DrawString("1", fBody, DrawingBrushes.Black, cQty, y);
                    g.DrawString(amt, fBody, DrawingBrushes.Black, cPrice, y);
                    g.DrawString(amt, fBody, DrawingBrushes.Black, cAmt, y);
                    y += lh + 2; Line(y); y += 6;

                    // ── SUB TOTAL ────────────────────────────────────────────────
                    Left2("Total Qty: 1", fBody);
                    // "Sub\nTotal  ₹XXXX" stacked on the right
                    float rW = colW * 0.50f;
                    float rX = right - rW;
                    //g.DrawString("Sub", fBody, DrawingBrushes.Black,
                                 //new DrawingRectF(rX, y, rW, lhs), sfR);
                    y += lhs;
                    g.DrawString("Total  " + amt, fBody, DrawingBrushes.Black,
                                 new DrawingRectF(rX, y, rW, lhs), sfR);
                    y += lh + 4; Line(y); y += 6;

                    // ── GRAND TOTAL ──────────────────────────────────────────────
                    g.DrawString("Grand Total  " + amt, fGrand, DrawingBrushes.Black,
                                 new DrawingRectF(left, y, colW, lh + 2), sfR);
                    y += lh + 6;

                    Left2("Paid via " + row.PaymentMode, fBody); y += lh + 4;
                    Line(y); y += 6;

                    // ── FOOTER ───────────────────────────────────────────────────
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

        // ─── Navigation ──────────────────────────────────────────────────────────
        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        private void Navigate<T>(Func<T> factory) where T : Window
        {
            try { var w = factory(); this.Close(); w.Show(); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void RouteToDashboard(object sender, RoutedEventArgs e)
            => Navigate(() => new MainWindow(Username, Role));
        private void RouteToCardDetails(object sender, RoutedEventArgs e)
            => Navigate(() => new CardDetails(Username, Role));
        private void RouteToNewCard(object sender, RoutedEventArgs e)
            => Navigate(() => new NewCard(Username, Role));
        private void RouteToCardReplacement(object sender, RoutedEventArgs e)
            => Navigate(() => new CardReplacement(Username, Role));
        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
            => Navigate(() => new RechargePlans(Username, Role));
        private void RouteToRecharge(object sender, RoutedEventArgs e)
            => Navigate(() => new Recharge(Username, Role));
        private void RouteToGameInfo(object sender, RoutedEventArgs e)
            => Navigate(() => new GameInfo(Username, Role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) 
            => Navigate(() => new GameInfo(Username, Role));

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
            => Navigate(() => new PaymentDetails(Username, Role));
        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
            => Navigate(() => new PremiumCustomers(Username, Role));
        private void RouteToManageUsers(object sender, RoutedEventArgs e)
            => Navigate(() => new ManageUsers(Username, Role));
        private void RouteToSettings(object sender, RoutedEventArgs e)
            => Navigate(() => new Settings(Username, Role));
        private void LogoutButton_Click(object sender, RoutedEventArgs e)
            => Navigate(() => new Login());

        // ─── Models ──────────────────────────────────────────────────────────────

        // ✅ FIX: data is { count, recharges:[...] } — not a bare List<BillRecord>
        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public DataWrapper data { get; set; }
        }

        public class DataWrapper
        {
            public int count { get; set; }
            public List<BillRecord> recharges { get; set; }
        }

        public class BillRecord
        {
            public int recharge_id { get; set; }
            public string bill_no { get; set; }
            public string UID { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
            public string planId { get; set; }
            public string rechargeType { get; set; }
            public int? rcPoints { get; set; }
            public int? bonusPoints { get; set; }
            public int? totalPoints { get; set; }
            public string payment_mode { get; set; }
            public string rechargeDate { get; set; }
            public string createdByName { get; set; }
        }

        public class BillRow
        {
            public int SNo { get; set; }
            public string BillNo { get; set; }
            public string CandName { get; set; }
            public string UID { get; set; }
            public string ContactNo { get; set; }
            public string RechargeType { get; set; }
            public string PlanId { get; set; }
            public string PaymentMode { get; set; }
            public int? RcPoints { get; set; }
            public int? BonusPoints { get; set; }
            public int? TotalPoints { get; set; }
            public string RechargeDate { get; set; }
        }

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