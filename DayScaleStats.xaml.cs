using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace arcadeAdminPanel
{
    public partial class DayScaleStats : Window
    {
        private static readonly HttpClient httpClient = new HttpClient();
        private List<GameReportData> allData = new List<GameReportData>();
        private int currentPage = 1;
        private const int itemsPerPage = 10;

        private string Username;
        private string Role;
        private string UserId;
        private string Token;

        public DayScaleStats(string Username, string Role, string UserId, string Token)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            this.UserId = UserId;
            this.Token = Token;

            Login_userText.Text = $"{GetGreeting()}, {Username}";
            LoadImage();
            FetchData();
        }

        // ── Greeting ────────────────────────────────────────────────────────────

        private string GetGreeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour < 12) return "Good Morning";
            if (hour < 17) return "Good Afternoon";
            if (hour < 21) return "Good Evening";
            return "Good Night";
        }

        // ── Logo ────────────────────────────────────────────────────────────────

        private void LoadImage()
        {
            string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
            LogoImage.Source = File.Exists(logoPath)
                ? new BitmapImage(new Uri(logoPath))
                : null;
        }

        // ── Read domain ─────────────────────────────────────────────────────────

        private string GetDomainNameFromFile()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");

            return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        }

        // ── Fetch game report ───────────────────────────────────────────────────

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

                string url = $"https://{domain}/index.php";

                var formData = new Dictionary<string, string>
                {
                    { "action", "gameReport" },
                    { "userId", UserId        },
                    { "token",  Token         }
                };

                var response = await httpClient.PostAsync(url, new FormUrlEncodedContent(formData));
                response.EnsureSuccessStatusCode();

                var body = await response.Content.ReadAsStringAsync();
                var apiResponse = JsonSerializer.Deserialize<ApiResponse>(body);

                if (apiResponse?.status == "success" && apiResponse.data != null)
                {
                    allData = apiResponse.data;

                    // API doesn't return a date — show today's date in the header
                    StatsDateText.Text = DateTime.Now.ToString("dd MMM yyyy");

                    currentPage = 1;
                    UpdateTable();
                }
                else
                {
                    MessageBox.Show(apiResponse?.message ?? "No data found.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // ── Pagination ──────────────────────────────────────────────────────────

        private void UpdateTable()
        {
            int start = (currentPage - 1) * itemsPerPage;
            if (start >= allData.Count) return;

            var pageData = allData
                .Skip(start)
                .Take(itemsPerPage)
                .Select((x, i) => new
                {
                    SNo = start + i + 1,
                    x.gameName,
                    x.plays,
                    x.revenue
                })
                .ToList();

            gameInfoTable.ItemsSource = pageData;
        }

        private void PreviousPage(object sender, RoutedEventArgs e)
        {
            if (currentPage > 1)
            {
                currentPage--;
                UpdateTable();
            }
        }

        private void NextPage(object sender, RoutedEventArgs e)
        {
            if (currentPage * itemsPerPage < allData.Count)
            {
                currentPage++;
                UpdateTable();
            }
        }

        // ── API Models ──────────────────────────────────────────────────────────

        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public List<GameReportData> data { get; set; }
        }

        public class GameReportData
        {
            public string gameName { get; set; }
            public int plays { get; set; }
            public string revenue { get; set; }
        }

        // ── Window drag ─────────────────────────────────────────────────────────

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                DragMove();
        }

        // ── Navigation ──────────────────────────────────────────────────────────

        private void RouteToDashboard(object sender, RoutedEventArgs e) => Navigate(new MainWindow(Username, Role));
        private void RouteToCardDetails(object sender, RoutedEventArgs e) => Navigate(new CardDetails(Username, Role));
        private void RouteToNewCard(object sender, RoutedEventArgs e) => Navigate(new NewCard(Username, Role));
        private void RouteToRechargePlans(object sender, RoutedEventArgs e) => Navigate(new RechargePlans(Username, Role));
        private void RouteToRecharge(object sender, RoutedEventArgs e) => Navigate(new Recharge(Username, Role));
        private void RouteToGameInfo(object sender, RoutedEventArgs e) => Navigate(new GameInfo(Username, Role));
        private void RouteToPaymentDetails(object sender, RoutedEventArgs e) => Navigate(new PaymentDetails(Username, Role));
        private void RouteToManageUsers(object sender, RoutedEventArgs e) => Navigate(new ManageUsers(Username, Role));
        private void RouteToSettings(object sender, RoutedEventArgs e) => Navigate(new Settings(Username, Role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            new Login().Show();
            Close();
        }

        private void Navigate(Window window)
        {
            window.Show();
            Close();
        }
    }
}