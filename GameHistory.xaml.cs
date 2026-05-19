using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;

namespace arcadeAdminPanel
{
    public partial class GameHistory : Window
    {
        // ─── HTTP client (shared) ──────────────────────────────────────────────
        private static readonly HttpClient _http = new HttpClient();

        // ─── Pagination state ─────────────────────────────────────────────────
        private List<GameReportItem> _allData = new List<GameReportItem>();
        private int _currentPage = 1;
        private const int ItemsPerPage = 10;

        // ─── Session ──────────────────────────────────────────────────────────
        private readonly string _username;
        private readonly string _role;

        // ──────────────────────────────────────────────────────────────────────
        public GameHistory(string username, string role)
        {
            InitializeComponent();
            _username = username;
            _role = role;

            Login_userText.Text = $"{GetGreeting()}, {_username}";
            LoadLogo();
            FetchReport();
        }

        // ─── Greeting ─────────────────────────────────────────────────────────
        private static string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h < 12) return "Good Morning";
            if (h < 17) return "Good Afternoon";
            if (h < 21) return "Good Evening";
            return "Good Night";
        }

        // ─── Logo ─────────────────────────────────────────────────────────────
        private void LoadLogo()
        {
            string path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");

            LogoImage.Source = File.Exists(path)
                ? new BitmapImage(new Uri(path))
                : null;
        }

        // ─── Domain helper ────────────────────────────────────────────────────
        private static string GetDomain()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");

            return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  FETCH  –  Game Report list
        // ═════════════════════════════════════════════════════════════════════
        private async void FetchReport()
        {
            string domain = GetDomain();
            if (string.IsNullOrEmpty(domain))
            {
                MessageBox.Show("Domain configuration not found.", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                string url = $"https://{domain}/index.php";

                var body = new Dictionary<string, string>
                {
                    { "action",  "gameReport" },
                    { "userId",  SessionManager.UserId.ToString() },
                    { "token",   SessionManager.Token }
                };

                var response = await _http.PostAsync(url, new FormUrlEncodedContent(body));
                response.EnsureSuccessStatusCode();

                string raw = await response.Content.ReadAsStringAsync();
                var apiResult = JsonSerializer.Deserialize<GameReportApiResponse>(raw);

                if (apiResult?.status == "success" && apiResult.data != null)
                {
                    _allData = apiResult.data;

                    // Summary cards
                    TotalGamesText.Text = _allData.Count.ToString();
                    TotalPlaysText.Text = _allData.Sum(g => g.plays).ToString();
                    TotalRevenueText.Text = "₹ " + _allData
                                               .Sum(g => double.TryParse(g.revenue, out double r) ? r : 0)
                                               .ToString("N0");

                    if (!string.IsNullOrWhiteSpace(apiResult.date))
                        ReportDateText.Text = apiResult.date;

                    _currentPage = 1;
                    RefreshGrid();
                }
                else
                {
                    MessageBox.Show(apiResult?.message ?? "No data returned.", "Info",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load game report:\n{ex.Message}", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─── Pagination helper ────────────────────────────────────────────────
        private void RefreshGrid()
        {
            int skip = (_currentPage - 1) * ItemsPerPage;
            int total = _allData.Count;
            int maxPages = (int)Math.Ceiling(total / (double)ItemsPerPage);

            if (skip >= total && total > 0)
            {
                _currentPage = maxPages;
                skip = (_currentPage - 1) * ItemsPerPage;
            }

            var pageItems = _allData
                .Skip(skip)
                .Take(ItemsPerPage)
                .Select((item, i) => new
                {
                    SNo = skip + i + 1,
                    item.gameName,
                    item.gameId,
                    item.plays,
                    revenue = "₹ " + item.revenue
                })
                .ToList();

            gameReportGrid.ItemsSource = pageItems;
            PageInfoText.Text = total > 0
                ? $"Page {_currentPage} of {maxPages}  ({total} games)"
                : "No data";
        }

        private void PreviousPage(object sender, RoutedEventArgs e)
        {
            if (_currentPage > 1) { _currentPage--; RefreshGrid(); }
        }

        private void NextPage(object sender, RoutedEventArgs e)
        {
            if (_currentPage * ItemsPerPage < _allData.Count) { _currentPage++; RefreshGrid(); }
        }

        // ═════════════════════════════════════════════════════════════════════
        //  VIEW DETAILS  –  Drill-down for a specific game (gameCustomers API)
        // ═════════════════════════════════════════════════════════════════════
        private async void ViewDetails_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn) || btn.Tag == null)
            {
                MessageBox.Show("Game ID not found.");
                return;
            }

            string gameId = btn.Tag.ToString();

            string domain = GetDomain();
            if (string.IsNullOrEmpty(domain))
            {
                MessageBox.Show("Domain configuration not found.");
                return;
            }

            try
            {
                string url = $"https://{domain}/index.php";

                var body = new Dictionary<string, string>
                {
                    { "action", "gameCustomers" },
                    { "gameId", gameId },
                    { "userId", SessionManager.UserId.ToString() },
                    { "token",  SessionManager.Token }
                };

                var response = await _http.PostAsync(url, new FormUrlEncodedContent(body));
                response.EnsureSuccessStatusCode();

                string raw = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<GameCustomersApiResponse>(raw);

                if (result?.status == "success" && result.data != null)
                {
                    // ── Populate header + mini-stat cards ──
                    var game = result.data.game;
                    DrillDownTitle.Text = $"Player History — {game?.gameName ?? gameId}";
                    DrillGameId.Text = game?.gameId ?? "—";
                    DrillTotalPlays.Text = game?.totalPlays.ToString() ?? "—";
                    DrillTotalCustomers.Text = game?.totalCustomers.ToString() ?? "—";
                    DrillTotalRevenue.Text = game != null ? "₹ " + game.totalRevenue : "—";

                    // ── Populate customer table ──
                    customerHistoryGrid.ItemsSource = result.data.customers;

                    // ── Switch view ──
                    SummaryPanel.Visibility = Visibility.Collapsed;
                    GameReportTable.Visibility = Visibility.Collapsed;
                    CustomerHistoryTable.Visibility = Visibility.Visible;
                }
                else
                {
                    MessageBox.Show(result?.message ?? "No customer records found.", "Info",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error fetching details:\n{ex.Message}", "Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BackToReport_Click(object sender, RoutedEventArgs e)
        {
            CustomerHistoryTable.Visibility = Visibility.Collapsed;
            SummaryPanel.Visibility = Visibility.Visible;
            GameReportTable.Visibility = Visibility.Visible;
        }

        // ═════════════════════════════════════════════════════════════════════
        //  API MODELS
        // ═════════════════════════════════════════════════════════════════════

        // ── gameReport response ──────────────────────────────────────────────
        public class GameReportApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public string date { get; set; }
            public List<GameReportItem> data { get; set; }
        }

        public class GameReportItem
        {
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int plays { get; set; }
            public string revenue { get; set; }
        }

        // ── gameCustomers response ───────────────────────────────────────────
        // Response shape:
        // {
        //   "status": "success",
        //   "message": "...",
        //   "data": {
        //       "game":      { gameId, gameName, totalPlays, totalCustomers, totalRevenue },
        //       "customers": [ { UID, candName, contactNo, playedCount, totalSpent, lastPlayed } ]
        //   }
        // }

        public class GameCustomersApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public GameCustomersData data { get; set; }
        }

        public class GameCustomersData
        {
            public GameSummary game { get; set; }
            public List<CustomerRecord> customers { get; set; }
        }

        public class GameSummary
        {
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int totalPlays { get; set; }
            public int totalCustomers { get; set; }
            public string totalRevenue { get; set; }
        }

        public class CustomerRecord
        {
            public string UID { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
            public int playedCount { get; set; }
            public string totalSpent { get; set; }
            public string lastPlayed { get; set; }
        }

        // ═════════════════════════════════════════════════════════════════════
        //  WINDOW DRAG
        // ═════════════════════════════════════════════════════════════════════
        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        // ═════════════════════════════════════════════════════════════════════
        //  NAVIGATION
        // ═════════════════════════════════════════════════════════════════════
        private void Navigate(Window w) { w.Show(); Close(); }

        private void RouteToDashboard(object sender, RoutedEventArgs e) => Navigate(new MainWindow(_username, _role));
        private void RouteToCardDetails(object sender, RoutedEventArgs e) => Navigate(new CardDetails(_username, _role));
        private void RouteToNewCard(object sender, RoutedEventArgs e) => Navigate(new NewCard(_username, _role));
        private void RouteToCardReplacement(object sender, RoutedEventArgs e) => Navigate(new CardReplacement(_username, _role));
        private void RouteToRechargePlans(object sender, RoutedEventArgs e) => Navigate(new RechargePlans(_username, _role));
        private void RouteToRecharge(object sender, RoutedEventArgs e) => Navigate(new Recharge(_username, _role));
        private void RouteToGameInfo(object sender, RoutedEventArgs e) => Navigate(new GameInfo(_username, _role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) => Navigate(new GameRefund(_username, _role));
        private void RouteToGameReport(object sender, RoutedEventArgs e) { /* already here */ }
        private void RouteToPaymentDetails(object sender, RoutedEventArgs e) => Navigate(new PaymentDetails(_username, _role));
        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e) => Navigate(new PremiumCustomers(_username, _role));
        private void RouteToManageUsers(object sender, RoutedEventArgs e) => Navigate(new ManageUsers(_username, _role));
        private void RouteToSettings(object sender, RoutedEventArgs e) => Navigate(new Settings(_username, _role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            new Login().Show();
            Close();
        }
    }
}