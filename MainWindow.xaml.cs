using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;
using System.IO;

namespace arcadeAdminPanel
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private static readonly HttpClient client = new HttpClient();
        private readonly string Username;
        private readonly string Role;
        private string domainName;


        public MainWindow(string username, string role)
        {
            InitializeComponent();

            Username = username;
            Role = role;

            DataContext = this;

            Login_userText.Text = $"{GetGreeting()}, {Username}";

            domainName = GetDomainNameFromFile();
            LoadImage();
            HideMenusByUser();
            HideCardsByUser();

            LoadData();
        }

        public MainWindow() { }

        // ── Bindable Properties ──────────────────────────────────────────────

        // Totals row
        private string totalCustomersText = "0";
        public string TotalCustomersText
        {
            get => totalCustomersText;
            set { totalCustomersText = value; OnPropertyChanged(nameof(TotalCustomersText)); }
        }

        private string totalGamesText = "0";
        public string TotalGamesText
        {
            get => totalGamesText;
            set { totalGamesText = value; OnPropertyChanged(nameof(TotalGamesText)); }
        }

        private string totalBillsText = "0";
        public string TotalBillsText
        {
            get => totalBillsText;
            set { totalBillsText = value; OnPropertyChanged(nameof(TotalBillsText)); }
        }

        // Today revenue row
        private string todayRechargeText = "₹0";
        public string TodayRechargeText
        {
            get => todayRechargeText;
            set { todayRechargeText = value; OnPropertyChanged(nameof(TodayRechargeText)); }
        }

        private string netRevenueText = "₹0";
        public string NetRevenueText
        {
            get => netRevenueText;
            set { netRevenueText = value; OnPropertyChanged(nameof(NetRevenueText)); }
        }

        private string refundsText = "₹0";
        public string RefundsText
        {
            get => refundsText;
            set { refundsText = value; OnPropertyChanged(nameof(RefundsText)); }
        }

        // Payment channels row
        private string cashText = "₹0";
        public string CashText
        {
            get => cashText;
            set { cashText = value; OnPropertyChanged(nameof(CashText)); }
        }

        private string onlineText = "₹0";
        public string OnlineText
        {
            get => onlineText;
            set { onlineText = value; OnPropertyChanged(nameof(OnlineText)); }
        }

        private string gameRevenueText = "₹0";
        public string GameRevenueText
        {
            get => gameRevenueText;
            set { gameRevenueText = value; OnPropertyChanged(nameof(GameRevenueText)); }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private string GetGreeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour < 12) return "Good Morning";
            if (hour < 17) return "Good Afternoon";
            if (hour < 21) return "Good Evening";
            return "Good Night";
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

        private void HideCardsByUser()
        {
            // Game Revenue card is Admin-only
            GameRevenueNumber.Visibility = Role == "User"
                ? Visibility.Collapsed
                : Visibility.Visible;

            // Refunds card is Admin-only
            RefundsCard.Visibility = Role == "User"
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void LoadImage()
        {
            try
            {
                string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
                LogoImage.Source = File.Exists(logoPath)
                    ? new BitmapImage(new Uri(logoPath))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
            catch { }
        }

        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            try
            {
                return File.Exists(filePath)
                    ? File.ReadAllText(filePath).Trim()
                    : throw new FileNotFoundException();
            }
            catch
            {
                MessageBox.Show("Domain file missing or unreadable", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
        }

        // ── Data Loading ─────────────────────────────────────────────────────

        private async void LoadData()
        {
            if (string.IsNullOrEmpty(domainName)) return;

            try
            {
                var dashboard = await FetchDashboard();
                if (dashboard?.data == null) return;

                var today = dashboard.data.today;
                var totals = dashboard.data.totals;

                // Totals row
                TotalCustomersText = totals.customers.ToString();
                TotalGamesText = totals.games.ToString();
                TotalBillsText = today.totalBills.ToString();

                // Today revenue row
                TodayRechargeText = "₹" + FormatAmount(today.totalRecharge);
                NetRevenueText = "₹" + today.netRevenue.ToString("N0");
                RefundsText = "₹" + today.refunds.ToString("N0");

                // Payment channels row
                CashText = "₹" + FormatAmount(today.cash);
                OnlineText = "₹" + FormatAmount(today.online);
                GameRevenueText = "₹" + today.gameRevenue.ToString("N0");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed loading dashboard: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Parses a string or numeric amount and formats with thousand separators.</summary>
        private static string FormatAmount(string raw)
        {
            return int.TryParse(raw, out int v) ? v.ToString("N0") : "0";
        }

        private async Task<string> PostToApi(Dictionary<string, string> formData)
        {
            try
            {
                // Endpoint changed: getapis.php → index.php
                string apiUrl = $"https://{domainName}/index.php";
                var response = await client.PostAsync(apiUrl, new FormUrlEncodedContent(formData));
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"API Error: {ex.Message}");
                return null;
            }
        }

        private async Task<DashboardApiResponse> FetchDashboard()
        {
            var raw = await PostToApi(new Dictionary<string, string>
    {
        { "action", "dashboard" },
        { "userId", SessionManager.UserId.ToString() },
        { "token", SessionManager.Token }
    });

            if (string.IsNullOrEmpty(raw))
            {
                MessageBox.Show("API returned empty response");
                return null;
            }

            // 🔥 DEBUG THIS
            //MessageBox.Show(raw);

            return JsonConvert.DeserializeObject<DashboardApiResponse>(raw);
        }

        // ── API Models ───────────────────────────────────────────────────────

        public class DashboardApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public DashboardData data { get; set; }
        }

        public class DashboardData
        {
            public TodayStats today { get; set; }
            public TotalCounts totals { get; set; }
        }

        public class TodayStats
        {
            public int totalBills { get; set; }
            public string totalRecharge { get; set; }   // comes as string in JSON
            public string cash { get; set; }   // comes as string in JSON
            public string online { get; set; }   // comes as string in JSON
            public int gameRevenue { get; set; }
            public int refunds { get; set; }
            public int netRevenue { get; set; }
        }

        public class TotalCounts
        {
            public int customers { get; set; }
            public int games { get; set; }
        }

        // ── INotifyPropertyChanged ───────────────────────────────────────────

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // ── UI Events ────────────────────────────────────────────────────────

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        private void Route<T>(T window) where T : Window
        {
            window.Show();
            Close();
        }

        private void GameInfoModule_MouseDown(object s, RoutedEventArgs e)
        {
            if (Role == "User")
            {
                MessageBox.Show("Access denied.", "Permission",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Route(new GameInfo(Username, Role));
        }

        // Navigation
        private void RouteToCardDetails(object s, RoutedEventArgs e) => Route(new CardDetails(Username, Role));
        private void RouteToNewCard(object s, RoutedEventArgs e) => Route(new NewCard(Username, Role));
        private void RouteToCardReplacement(object s, RoutedEventArgs e) => Route(new CardReplacement(Username, Role));
        private void RouteToRechargePlans(object s, RoutedEventArgs e) => Route(new RechargePlans(Username, Role));
        private void RouteToRecharge(object s, RoutedEventArgs e) => Route(new Recharge(Username, Role));
        private void RouteToGameInfo(object s, RoutedEventArgs e) => Route(new GameInfo(Username, Role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) => Route(new GameRefund(Username, Role));
        private void RouteToOverallCustomers(object s, RoutedEventArgs e) => Route(new CardDetails(Username, Role));
        private void RouteToPaymentDetails(object s, RoutedEventArgs e) => Route(new PaymentDetails(Username, Role));
        private void RouteToPremiumCustomers(object s, RoutedEventArgs e) => Route(new PremiumCustomers(Username, Role));
        private void RouteToManageUsers(object s, RoutedEventArgs e) => Route(new ManageUsers(Username, Role));
        private void RouteToSettings(object s, RoutedEventArgs e) => Route(new Settings(Username, Role));
        private void InfoGameCard_MouseDown(object s, RoutedEventArgs e) => Route(new GameHistory(Username, Role));
        private void BillRoute_MouseDown(object sender, MouseButtonEventArgs e){ Route(new Bills(Username, Role));}
        private void LogoutButton_Click(object s, RoutedEventArgs e) => Route(new Login());
    }
}