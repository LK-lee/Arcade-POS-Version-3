using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace arcadeAdminPanel
{
    public partial class PremiumCustomers : Window
    {
        private static readonly HttpClient httpClient = new HttpClient();
        private List<TopCustomerData> allData = new List<TopCustomerData>();

        private int currentPage = 1;
        private const int itemsPerPage = 10;
        private string Username;
        private string Role;

        public PremiumCustomers(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;

            Login_userText.Text = $"{GetGreeting()} {Username}";
            LoadImage();
            HideMenusByUser();
            FetchData();
        }

        // ---------------- GREETING ----------------
        private string GetGreeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour < 12) return "Good Morning";
            if (hour < 17) return "Good Afternoon";
            if (hour < 21) return "Good Evening";
            return "Good Night";
        }

        // ---------------- LOGO ----------------
        private void LoadImage()
        {
            string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
            LogoImage.Source = File.Exists(logoPath)
                ? new BitmapImage(new Uri(logoPath))
                : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
        }

        // ---------------- HIDE MENUS ----------------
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

        // ---------------- DOMAIN ----------------
        private string GetDomainNameFromFile()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        }

        // ---------------- FETCH TOP CUSTOMERS ----------------
        private async void FetchData()
        {
            try
            {
                string domain = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domain))
                {
                    MessageBox.Show("Domain not found.");
                    return;
                }

                var response = await httpClient.PostAsync(
                    $"https://{domain}/index.php",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "action", "topCustomers"      },
                        { "token",  SessionManager.Token  },
                        { "userId", SessionManager.UserId.ToString() }
                    })
                );

                response.EnsureSuccessStatusCode();

                var body = await response.Content.ReadAsStringAsync();
                var apiResponse = JsonSerializer.Deserialize<TopCustomersResponse>(body);

                if (apiResponse?.status == "success" &&
                    apiResponse.data != null &&
                    apiResponse.data.Count > 0)
                {
                    allData = apiResponse.data;
                    currentPage = 1;

                    NoDataText.Visibility = Visibility.Collapsed;
                    gameInfoTable.Visibility = Visibility.Visible;

                    UpdateTable();
                }
                else
                {
                    ShowNoData();
                }
            }
            catch
            {
                ShowNoData();
            }
        }

        // ---------------- UID CLICK → GAME HISTORY ----------------
        private void UID_Click(object sender, MouseButtonEventArgs e)
        {
            var tb = sender as TextBlock;
            if (tb == null || string.IsNullOrWhiteSpace(tb.Text)) return;

            var customer = allData.FirstOrDefault(c => c.uid == tb.Text);

            if (customer == null)
            {
                MessageBox.Show("Customer not found.");
                return;
            }

            if (customer.gamesHistory == null || customer.gamesHistory.Count == 0)
            {
                MessageBox.Show($"{customer.candName} has no game history yet.");
                return;
            }

            CustomerDetailHeaderText.Text = $"{customer.candName}  |  UID: {customer.uid}";

            customerHistoryTable.ItemsSource = customer.gamesHistory
                .Select(g => new
                {
                    g.gameName,
                    g.playedCount,
                    g.totalSpentPoints,
                    g.totalRewardPoints,
                    g.lastPlayed
                })
                .ToList();

            CR.Visibility = Visibility.Collapsed;
            GameCustomerHistoryTable.Visibility = Visibility.Visible;
        }

        // ---------------- PAGINATION ----------------
        private void UpdateTable()
        {
            if (allData == null || allData.Count == 0) { ShowNoData(); return; }

            int start = (currentPage - 1) * itemsPerPage;

            gameInfoTable.ItemsSource = allData
                .Skip(start)
                .Take(itemsPerPage)
                .Select((x, i) => new
                {
                    SNo = start + i + 1,
                    x.uid,
                    x.candName,
                    x.contactNo,
                    x.totalRecharge,
                    x.totalPoints,
                    x.totalPoints_balance,
                    x.totalGamesPlayed
                })
                .ToList();
        }

        private void ShowNoData()
        {
            allData.Clear();
            gameInfoTable.ItemsSource = null;
            gameInfoTable.Visibility = Visibility.Collapsed;
            NoDataText.Visibility = Visibility.Visible;
        }

        private void PreviousPage(object sender, RoutedEventArgs e)
        {
            if (currentPage > 1) { currentPage--; UpdateTable(); }
        }

        private void NextPage(object sender, RoutedEventArgs e)
        {
            if (currentPage * itemsPerPage < allData.Count) { currentPage++; UpdateTable(); }
        }

        // ---------------- BACK ----------------
        private void BackToStats_Click(object sender, RoutedEventArgs e)
        {
            customerHistoryTable.ItemsSource = null;
            GameCustomerHistoryTable.Visibility = Visibility.Collapsed;
            CR.Visibility = Visibility.Visible;
        }

        // ---------------- MODELS ----------------
        public class TopCustomersResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public List<TopCustomerData> data { get; set; }
        }

        public class TopCustomerData
        {
            public string uid { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
            public int totalPoints { get; set; }
            public int totalPoints_balance { get; set; }
            public int totalGamesPlayed { get; set; }
            public string totalSpent { get; set; }
            public string totalRecharge { get; set; }
            public List<GameHistoryData> gamesHistory { get; set; }
        }

        public class GameHistoryData
        {
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int playedCount { get; set; }
            public string totalSpentPoints { get; set; }
            public string totalRewardPoints { get; set; }
            public string lastPlayed { get; set; }
        }

        // ---------------- WINDOW DRAG ----------------
        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        // ---------------- NAVIGATION ----------------
        private void RouteToDashboard(object sender, RoutedEventArgs e) => Navigate(new MainWindow(Username, Role));
        private void RouteToCardDetails(object sender, RoutedEventArgs e) => Navigate(new CardDetails(Username, Role));
        private void RouteToNewCard(object sender, RoutedEventArgs e) => Navigate(new NewCard(Username, Role));
        private void RouteToCardReplacement(object s, RoutedEventArgs e) => Navigate(new CardReplacement(Username, Role));
        private void RouteToRechargePlans(object sender, RoutedEventArgs e) => Navigate(new RechargePlans(Username, Role));
        private void RouteToRecharge(object sender, RoutedEventArgs e) => Navigate(new Recharge(Username, Role));
        private void RouteToGameInfo(object sender, RoutedEventArgs e) => Navigate(new GameInfo(Username, Role));
        private void RouteToGameRefund(object s, RoutedEventArgs e) => Navigate(new GameRefund(Username, Role));
        private void RouteToPremiumCustomers(object s, RoutedEventArgs e) => Navigate(new PremiumCustomers(Username, Role));
        private void RouteToPaymentDetails(object sender, RoutedEventArgs e) => Navigate(new PaymentDetails(Username, Role));
        private void RouteToManageUsers(object sender, RoutedEventArgs e) => Navigate(new ManageUsers(Username, Role));
        private void RouteToSettings(object sender, RoutedEventArgs e) => Navigate(new Settings(Username, Role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            new Login().Show();
            Close();
        }

        private void Navigate(Window window) { window.Show(); Close(); }
    }
}