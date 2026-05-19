// C# 7.3 compatible — no nullable reference types, no collection expressions,
// no relational/not/or patterns, no target-typed new, no deconstruction of KeyValuePair

using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;

namespace arcadeAdminPanel
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Response models — no nullable annotations (C# 7.3 compatible)
    // ═══════════════════════════════════════════════════════════════════════════

    public sealed class CustomerListResponse
    {
        [JsonPropertyName("status")] public string status { get; set; }
        [JsonPropertyName("message")] public string message { get; set; }
        [JsonPropertyName("data")] public List<CustomerListItem> data { get; set; }
    }

    public sealed class CustomerListItem
    {
        [JsonPropertyName("uid")] public string uid { get; set; }
        [JsonPropertyName("candName")] public string candName { get; set; }
        [JsonPropertyName("contactNo")] public string contactNo { get; set; }
        [JsonPropertyName("email")] public string email { get; set; }
        [JsonPropertyName("status")] public string status { get; set; }
    }

    public sealed class CustomerHistoryResponse
    {
        [JsonPropertyName("status")] public string status { get; set; }
        [JsonPropertyName("message")] public string message { get; set; }
        [JsonPropertyName("data")] public CustomerHistoryData data { get; set; }
    }

    public sealed class CustomerHistoryData
    {
        [JsonPropertyName("customer")] public CustInfo customer { get; set; }
        [JsonPropertyName("wallet")] public WalletInfo wallet { get; set; }
        [JsonPropertyName("summary")] public SummaryInfo summary { get; set; }
        [JsonPropertyName("recharges")] public List<RechargeRecord> recharges { get; set; } = new List<RechargeRecord>();
        [JsonPropertyName("games")] public List<GameRecord> games { get; set; } = new List<GameRecord>();
        [JsonPropertyName("refunds")] public List<RefundRecord> refunds { get; set; } = new List<RefundRecord>();
    }

    public sealed class CustInfo
    {
        [JsonPropertyName("id")] public int id { get; set; }
        [JsonPropertyName("uid")] public string uid { get; set; }
        [JsonPropertyName("candName")] public string candName { get; set; }
        [JsonPropertyName("contactNo")] public string contactNo { get; set; }
        [JsonPropertyName("email")] public string email { get; set; }
        [JsonPropertyName("status")] public string status { get; set; }
        [JsonPropertyName("created_at")] public string created_at { get; set; }
        [JsonPropertyName("card_status")] public int card_status { get; set; }
        [JsonPropertyName("is_updated")] public int is_updated { get; set; }
    }

    public sealed class WalletInfo
    {
        [JsonPropertyName("totalPoints")] public int totalPoints { get; set; }
        [JsonPropertyName("totalPoints_balance")] public int totalPoints_balance { get; set; }
        [JsonPropertyName("totalPoints_spent")] public int totalPoints_spent { get; set; }
        [JsonPropertyName("totalRecharges")] public int totalRecharges { get; set; }
        [JsonPropertyName("totalGames")] public int totalGames { get; set; }
    }

    public sealed class SummaryInfo
    {
        [JsonPropertyName("totalRecharge")] public int totalRecharge { get; set; }
        [JsonPropertyName("totalBonus")] public int totalBonus { get; set; }
        [JsonPropertyName("totalSpent")] public int totalSpent { get; set; }
        [JsonPropertyName("balance")] public int balance { get; set; }
    }

    public sealed class RechargeRecord
    {
        [JsonPropertyName("id")] public int id { get; set; }
        [JsonPropertyName("planId")] public string planId { get; set; }
        [JsonPropertyName("rcPoints")] public int rcPoints { get; set; }
        [JsonPropertyName("bonusPoints")] public int bonusPoints { get; set; }
        [JsonPropertyName("payment_mode")] public string payment_mode { get; set; }
        [JsonPropertyName("rechargeDate")] public string rechargeDate { get; set; }
        [JsonPropertyName("employee")] public string employee { get; set; }
    }

    public sealed class GameRecord
    {
        [JsonPropertyName("gameName")] public string gameName { get; set; }
        [JsonPropertyName("gameId")] public string gameId { get; set; }
        [JsonPropertyName("spentPoints")] public int spentPoints { get; set; }
        [JsonPropertyName("gameStartDate")] public string gameStartDate { get; set; }
        [JsonPropertyName("status")] public string status { get; set; }
    }

    public sealed class RefundRecord
    {
        [JsonPropertyName("refund_points")] public int refund_points { get; set; }
        [JsonPropertyName("reason")] public string reason { get; set; }
        [JsonPropertyName("created_at")] public string created_at { get; set; }
    }

    // ── checkCard response ───────────────────────────────────────────────────

    public sealed class CheckCardExistsResponse
    {
        [JsonPropertyName("status")] public string status { get; set; }
        [JsonPropertyName("message")] public string message { get; set; }
        [JsonPropertyName("data")] public CheckCardExistsWrapper data { get; set; }
    }

    public sealed class CheckCardExistsWrapper
    {
        [JsonPropertyName("exists")] public bool exists { get; set; }
        [JsonPropertyName("data")] public CheckCardExistsData data { get; set; }
    }

    public sealed class CheckCardExistsData
    {
        [JsonPropertyName("uid")] public string uid { get; set; }
        [JsonPropertyName("candName")] public string candName { get; set; }
        [JsonPropertyName("contactNo")] public string contactNo { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Code-behind
    // ═══════════════════════════════════════════════════════════════════════════

    public partial class CardDetails : Window
    {
        // ── Fields ───────────────────────────────────────────────────────────

        private readonly string _username;
        private readonly string _role;

        private static readonly HttpClient _http = new HttpClient();

        private static readonly JsonSerializerOptions _jsonOpts =
            new JsonSerializerOptions(JsonSerializerDefaults.Web);

        // Customer list
        private List<CustomerListItem> _allCustomers = new List<CustomerListItem>();
        private int _listPage = 1;
        private const int ListPageSize = 10;

        // Detail tab data
        private List<GameRecord> _games = new List<GameRecord>();
        private List<RechargeRecord> _recharges = new List<RechargeRecord>();
        private List<RefundRecord> _refunds = new List<RefundRecord>();

        private int _gamePage = 1;
        private int _payPage = 1;
        private int _refundPage = 1;
        private const int TabPageSize = 8;

        // RFID serial port
        private SerialPort _port = null;
        private readonly StringBuilder _rfidBuffer = new StringBuilder();
        private string _lastScannedUid = string.Empty;
        private DateTime _lastScanTime = DateTime.MinValue;

        private readonly string _portFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Arcard", "SecureKey", "secretPort.txt");

        // ── Constructor ──────────────────────────────────────────────────────

        public CardDetails(string username, string role)
        {
            InitializeComponent();

            _username = username;
            _role = role;

            Login_userText.Text = GetGreeting() + ", " + username;
            searchTextBox.Text = "Search...";
            searchTextBox.Foreground = new SolidColorBrush(Colors.Gray);

            ImageLoad();
            HideMenusByRole();
            var _ = LoadCustomerListAsync();
        }

        // ── Utility helpers ──────────────────────────────────────────────────

        private static string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        private static string ReadDomain()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");

            if (!File.Exists(path))
                throw new FileNotFoundException("Domain secret file not found.", path);

            return File.ReadAllText(path).Trim();
        }

        private static string ApiUrl
        {
            get { return "https://" + ReadDomain() + "/index.php"; }
        }

        private static Dictionary<string, string> AuthForm(string action)
        {
            return new Dictionary<string, string>
            {
                ["action"] = action,
                ["token"] = SessionManager.Token,
                ["userId"] = SessionManager.UserId.ToString()
            };
        }

        private void HideMenusByRole()
        {
            if (_role != "User") return;
            MenuRechargePlans.Visibility = Visibility.Collapsed;
            MenuGameInfo.Visibility = Visibility.Collapsed;
            MenuPaymentDetails.Visibility = Visibility.Collapsed;
            MenuManageUsersItem.Visibility = Visibility.Collapsed;
            MenuSettingsItem.Visibility = Visibility.Collapsed;
        }

        private void ImageLoad()
        {
            var images = new Dictionary<string, Image>
            {
                { "funtimelogo",  LogoImage },
                { "swipeCard-1",  Swipe     }
            };

            foreach (var kvp in images)
            {
                string key = kvp.Key;
                Image img = kvp.Value;

                string path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "images", key + ".png");

                img.Source = File.Exists(path)
                    ? new BitmapImage(new Uri(path))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
        }

        // ── Customer list ────────────────────────────────────────────────────

        private async Task LoadCustomerListAsync()
        {
            try
            {
                var resp = await _http.PostAsync(
                    ApiUrl, new FormUrlEncodedContent(AuthForm("getCustomers")));
                string json = await resp.Content.ReadAsStringAsync();
                var parsed = JsonSerializer.Deserialize<CustomerListResponse>(json, _jsonOpts);

                if (parsed != null && parsed.status == "success" && parsed.data != null)
                {
                    _allCustomers = parsed.data;
                    _listPage = 1;
                    BindCustomerList();
                }
                else
                {
                    MessageBox.Show("Failed to load customer list: " +
                        (parsed != null ? parsed.message : "null response"));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading customer list:\n" + ex.Message);
            }
        }

        private void BindCustomerList(bool isSearch = false)
        {
            if (_allCustomers == null || _allCustomers.Count == 0)
            {
                RechargePlansTable.ItemsSource = null;
                return;
            }

            IEnumerable<CustomerListItem> filtered = _allCustomers;

            if (isSearch)
            {
                string q = searchTextBox.Text.Trim().ToLowerInvariant();
                if (!string.IsNullOrWhiteSpace(q) && q != "search...")
                {
                    filtered = _allCustomers.Where(c =>
                        (c.candName ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (c.contactNo ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (c.email ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                }
            }

            var list = filtered.ToList();
            int start = (_listPage - 1) * ListPageSize;
            if (start >= list.Count) { _listPage = 1; start = 0; }

            RechargePlansTable.ItemsSource = list
                .Skip(start).Take(ListPageSize)
                .Select((c, i) => new
                {
                    SNo = start + i + 1,
                    c.candName,
                    c.contactNo,
                    c.email,
                    c.uid,
                    status = string.IsNullOrEmpty(c.status) ? "—" : c.status
                }).ToList();
        }

        private void PreviousPage(object sender, RoutedEventArgs e)
        {
            if (_listPage > 1) { _listPage--; BindCustomerList(); }
        }

        private void NextPage(object sender, RoutedEventArgs e)
        {
            if (_listPage * ListPageSize < _allCustomers.Count) { _listPage++; BindCustomerList(); }
        }

        // ── Search textbox ───────────────────────────────────────────────────

        private void SearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (searchTextBox.Text == "Search...")
            {
                searchTextBox.Text = string.Empty;
                searchTextBox.Foreground = new SolidColorBrush(Colors.White);
            }
        }

        private void SearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(searchTextBox.Text))
            {
                searchTextBox.Text = "Search...";
                searchTextBox.Foreground = new SolidColorBrush(Colors.Gray);
            }
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
            => BindCustomerList(isSearch: true);

        // ── Contact click (table row) ────────────────────────────────────────

        private async void Contact_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null) return;

            dynamic row = btn.DataContext;
            if (row == null) return;

            string uid = row.uid as string;
            if (!string.IsNullOrEmpty(uid))
                await OpenCustomerDetailAsync(uid);
        }

        // ── Scan button ──────────────────────────────────────────────────────

        private void ScanButton_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();

            if (rrdevice.Visibility != Visibility.Visible)
            {
                CardDetailsTable.Visibility = Visibility.Collapsed;
                ViewCardDetails.Visibility = Visibility.Collapsed;
                rrdevice.Visibility = Visibility.Visible;
                lblStatus.Content = "Waiting for Scan..";
                lblStatus.Foreground = Brushes.White;
                MainScrollViewer.ScrollToTop();
                _rfidBuffer.Clear();
                _lastScannedUid = string.Empty;
                ConnectToPort();
            }
            else
            {
                rrdevice.Visibility = Visibility.Collapsed;
                CardDetailsTable.Visibility = Visibility.Visible;
            }
        }

        // ── Serial port ──────────────────────────────────────────────────────

        private void ConnectToPort()
        {
            try
            {
                if (!File.Exists(_portFilePath))
                {
                    MessageBox.Show("Port settings file not found.");
                    SetPortStatus(false);
                    return;
                }

                string[] parts = File.ReadAllText(_portFilePath).Trim().Split(',');
                int baud;
                if (parts.Length != 2 ||
                    !int.TryParse(parts[1].Trim(), out baud) || baud <= 0)
                {
                    MessageBox.Show("Invalid port file format.");
                    SetPortStatus(false);
                    return;
                }

                _port = new SerialPort
                {
                    PortName = parts[0].Trim(),
                    BaudRate = baud,
                    Parity = Parity.None,
                    DataBits = 8,
                    StopBits = StopBits.One,
                    Handshake = Handshake.None,
                    ReadTimeout = 500,
                    Encoding = Encoding.ASCII
                };
                _port.DataReceived += SerialPort_DataReceived;
                _port.Open();
                SetPortStatus(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Port error: " + ex.Message);
                SetPortStatus(false);
            }
        }

        private void SetPortStatus(bool ok)
        {
            Dispatcher.Invoke(() =>
            {
                portstatus.Background = new SolidColorBrush(ok ? Colors.Green : Colors.Red);
                lblStatus.Foreground = new SolidColorBrush(ok ? Colors.Green : Colors.Red);
            });
        }

        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (_port != null)
                    _rfidBuffer.Append(_port.ReadExisting());

                if (!_rfidBuffer.ToString().Contains('\n')) return;

                string uid = _rfidBuffer.ToString().Trim();
                _rfidBuffer.Clear();

                if (string.IsNullOrWhiteSpace(uid) || uid.Length <= 3) return;

                // ── Filter ghost / hardware-default UIDs ────────────────────
                string stripped = uid.Replace(" ", "").Replace(":", "").ToUpperInvariant();
                if (stripped.Replace("0", "").Length == 0) return;          // 00000000
                if (stripped == "FFFFFFFF" || stripped == "FFFFFFFFFFFFFFFF") return; // broadcast

                // ── Debounce: skip same UID within 1.5 s ────────────────────
                if (uid == _lastScannedUid &&
                    (DateTime.Now - _lastScanTime).TotalMilliseconds < 1500) return;

                _lastScannedUid = uid;
                _lastScanTime = DateTime.Now;

                Dispatcher.InvokeAsync(() => HandleScannedUidAsync(uid));
            }
            catch { /* suppress transient read errors */ }
        }

        private async Task HandleScannedUidAsync(string uid)
        {
            lblStatus.Content = "Validating card…";
            lblStatus.Foreground = Brushes.Orange;

            // Step 1 — check if card is registered
            CheckCardExistsResponse check = await CheckCardExistsAsync(uid);

            if (check == null || check.status != "success")
            {
                lblStatus.Content = "API error — try again";
                lblStatus.Foreground = Brushes.Red;
                return;
            }

            if (!check.data.exists)
            {
                lblStatus.Content = "Card not registered";
                lblStatus.Foreground = Brushes.Red;

                await Task.Delay(3000);

                if (rrdevice.Visibility == Visibility.Visible)
                {
                    lblStatus.Content = "Scan Another Card";
                    lblStatus.Foreground = Brushes.LightGreen;
                }
                return;
            }

            // Step 2 — registered: load history
            lblStatus.Content = "Card found! Loading…";
            lblStatus.Foreground = Brushes.LightGreen;

            ClosePort();
            ShowDetailView();
            await FetchCustomerHistoryAsync(uid);
        }

        private async Task<CheckCardExistsResponse> CheckCardExistsAsync(string uid)
        {
            try
            {
                var form = AuthForm("checkCard");
                form["uid"] = uid;
                var resp = await _http.PostAsync(ApiUrl, new FormUrlEncodedContent(form));
                string json = await resp.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<CheckCardExistsResponse>(json, _jsonOpts);
            }
            catch { return null; }
        }

        private void ClosePort()
        {
            try
            {
                if (_port != null)
                {
                    _port.DataReceived -= SerialPort_DataReceived;
                    if (_port.IsOpen) _port.Close();
                    _port.Dispose();
                    _port = null;
                }
            }
            catch { /* suppress disposal errors */ }
        }

        // ── Customer detail view ─────────────────────────────────────────────

        private async Task OpenCustomerDetailAsync(string uid)
        {
            ShowDetailView();
            await FetchCustomerHistoryAsync(uid);
        }

        private void ShowDetailView()
        {
            CardDetailsTable.Visibility = Visibility.Collapsed;
            rrdevice.Visibility = Visibility.Collapsed;
            ViewCardDetails.Visibility = Visibility.Visible;
            MainScrollViewer.ScrollToTop();
        }

        private void BackToList_Click(object sender, RoutedEventArgs e)
        {
            ClosePort();
            ViewCardDetails.Visibility = Visibility.Collapsed;
            CardDetailsTable.Visibility = Visibility.Visible;
            MainScrollViewer.ScrollToTop();
        }

        private async Task<bool> FetchCustomerHistoryAsync(string uid)
        {
            try
            {
                var form = AuthForm("customerHistory");
                form["uid"] = uid;

                var resp = await _http.PostAsync(ApiUrl, new FormUrlEncodedContent(form));
                string json = await resp.Content.ReadAsStringAsync();
                var parsed = JsonSerializer.Deserialize<CustomerHistoryResponse>(json, _jsonOpts);

                if (parsed == null || parsed.status != "success" || parsed.data == null)
                {
                    MessageBox.Show("Error: " + (parsed != null ? parsed.message : "Unknown error"));
                    return false;
                }

                var d = parsed.data;
                BindCustomerInfo(d.customer, d.wallet);

                _games = d.games ?? new List<GameRecord>();
                _recharges = d.recharges ?? new List<RechargeRecord>();
                _refunds = d.refunds ?? new List<RefundRecord>();

                _gamePage = _payPage = _refundPage = 1;

                BindGamesTab();
                BindPaymentTab();
                BindRefundTab();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to load customer history:\n" + ex.Message);
                return false;
            }
        }

        private void BindCustomerInfo(CustInfo c, WalletInfo w)
        {
            Dispatcher.Invoke(() =>
            {
                CardUID.Content = (c != null ? c.uid : null) ?? "—";
                CardName.Content = (c != null ? c.candName : null) ?? "—";
                CardContact.Content = (c != null ? c.contactNo : null) ?? "—";
                CardEmail.Content = (c != null && !string.IsNullOrEmpty(c.email)) ? c.email : "—";
                CardBalanceCredits.Content = w != null ? w.totalPoints_balance.ToString() : "0";
                CardSpentCredits.Content = w != null ? w.totalPoints_spent.ToString() : "0";
            });
        }

        // ── Tab binding ──────────────────────────────────────────────────────

        private void BindGamesTab()
        {
            if (_games == null || _games.Count == 0)
            {
                gameInfoTable.ItemsSource = null;
                return;
            }

            int start = (_gamePage - 1) * TabPageSize;
            if (start >= _games.Count) { _gamePage = 1; start = 0; }

            gameInfoTable.ItemsSource = _games
                .Skip(start).Take(TabPageSize)
                .Select((g, i) => new
                {
                    SNo = start + i + 1,
                    g.gameName,
                    g.gameId,
                    g.spentPoints,
                    g.gameStartDate,
                    status = string.IsNullOrEmpty(g.status) ? "—" : g.status
                }).ToList();
        }

        private void BindPaymentTab()
        {
            if (_recharges == null || _recharges.Count == 0)
            {
                paymentInfoTable.ItemsSource = null;
                return;
            }

            int start = (_payPage - 1) * TabPageSize;
            if (start >= _recharges.Count) { _payPage = 1; start = 0; }

            paymentInfoTable.ItemsSource = _recharges
                .Skip(start).Take(TabPageSize)
                .Select((r, i) => new
                {
                    SNo = start + i + 1,
                    r.planId,
                    payment_mode = string.IsNullOrEmpty(r.payment_mode) ? "—" : r.payment_mode,
                    r.rcPoints,
                    r.bonusPoints,
                    TotalCredits = r.rcPoints + r.bonusPoints,
                    employee = string.IsNullOrEmpty(r.employee) ? "—" : r.employee,
                    r.rechargeDate
                }).ToList();
        }

        private void BindRefundTab()
        {
            if (_refunds == null || _refunds.Count == 0)
            {
                refundInfoTable.ItemsSource = null;
                return;
            }

            int start = (_refundPage - 1) * TabPageSize;
            if (start >= _refunds.Count) { _refundPage = 1; start = 0; }

            refundInfoTable.ItemsSource = _refunds
                .Skip(start).Take(TabPageSize)
                .Select((r, i) => new
                {
                    SNo = start + i + 1,
                    r.refund_points,
                    reason = string.IsNullOrEmpty(r.reason) ? "—" : r.reason,
                    r.created_at
                }).ToList();
        }

        // ── Tab pagination ───────────────────────────────────────────────────

        private void GamePrevPage(object sender, RoutedEventArgs e)
        { if (_gamePage > 1) { _gamePage--; BindGamesTab(); } }

        private void GameNextPage(object sender, RoutedEventArgs e)
        { if (_gamePage * TabPageSize < _games.Count) { _gamePage++; BindGamesTab(); } }

        private void PaymentPrevPage(object sender, RoutedEventArgs e)
        { if (_payPage > 1) { _payPage--; BindPaymentTab(); } }

        private void PaymentNextPage(object sender, RoutedEventArgs e)
        { if (_payPage * TabPageSize < _recharges.Count) { _payPage++; BindPaymentTab(); } }

        private void RefundPrevPage(object sender, RoutedEventArgs e)
        { if (_refundPage > 1) { _refundPage--; BindRefundTab(); } }

        private void RefundNextPage(object sender, RoutedEventArgs e)
        { if (_refundPage * TabPageSize < _refunds.Count) { _refundPage++; BindRefundTab(); } }

        // ── Drag / window ────────────────────────────────────────────────────

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        // ── Navigation ───────────────────────────────────────────────────────

        private void Navigate<T>(Func<T> factory) where T : Window
        {
            ClosePort();
            T w = factory();
            Close();
            w.Show();
        }

        private void RouteToDashboard(object sender, RoutedEventArgs e)
            => Navigate(() => new MainWindow(_username, _role));

        private void RouteToNewCard(object sender, RoutedEventArgs e)
            => Navigate(() => new NewCard(_username, _role));

        private void RouteToCardReplacement(object sender, RoutedEventArgs e)
            => Navigate(() => new CardReplacement(_username, _role));

        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
            => Navigate(() => new RechargePlans(_username, _role));

        private void RouteToRecharge(object sender, RoutedEventArgs e)
            => Navigate(() => new Recharge(_username, _role));

        private void RouteToGameInfo(object sender, RoutedEventArgs e)
            => Navigate(() => new GameInfo(_username, _role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) => Navigate(() => new GameRefund(_username, _role));

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
            => Navigate(() => new PaymentDetails(_username, _role));

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
            => Navigate(() => new PremiumCustomers(_username, _role));

        private void RouteToManageUsers(object sender, RoutedEventArgs e)
            => Navigate(() => new ManageUsers(_username, _role));

        private void RouteToSettings(object sender, RoutedEventArgs e)
            => Navigate(() => new Settings(_username, _role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
            => Navigate(() => new Login());
    }
}