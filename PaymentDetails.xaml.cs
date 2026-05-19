using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace arcadeAdminPanel
{
    public partial class PaymentDetails : Window
    {
        private List<PaymentRecord> allData = new List<PaymentRecord>();
        private int currentPage = 1;
        private const int ItemsPerPage = 10;
        private string Username;
        private string Role;

        public PaymentDetails(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            Login_userText.Text = $"{GetGreeting()}, {Username}";
            ImageLoad();
            FetchData();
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

        // ─── API ─────────────────────────────────────────────────────────────────

        private async void FetchData()
        {
            string domain = GetDomain();
            if (string.IsNullOrEmpty(domain)) return;

            string apiUrl = $"https://{domain}/index.php";

            string fromDate = fromDatePicker.SelectedDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            string toDate = toDatePicker.SelectedDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            string paymentMode = (paymentModeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All";

            // Build form payload — only add payment_mode when not "All"
            var form = new Dictionary<string, string>
            {
                { "action",    "getPaymentDetails" },
                { "token",     SessionManager.Token },
                { "userId",    SessionManager.UserId.ToString() },
                { "from_date", fromDate },
                { "to_date",   toDate }
            };

            if (!string.IsNullOrEmpty(paymentMode) && paymentMode != "All")
                form["payment_mode"] = paymentMode;

            try
            {
                using (HttpClient client = new HttpClient())
                {
                    var response = await client.PostAsync(
                        apiUrl,
                        new FormUrlEncodedContent(form)
                    );

                    response.EnsureSuccessStatusCode();

                    string body = await response.Content.ReadAsStringAsync();

                    if (string.IsNullOrWhiteSpace(body))
                    {
                        MessageBox.Show("API returned an empty response.");
                        return;
                    }

                    var opts = new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    };

                    var api = JsonSerializer.Deserialize<ApiResponse>(body, opts);

                    if (api?.status == "success" && api.data != null)
                    {
                        allData = api.data.list ?? new List<PaymentRecord>();

                        currentPage = 1;

                        UpdateTable();

                        UpdateTotals(api.data.totals);

                        RecordCountText.Text =
                            $"{allData.Count} record{(allData.Count == 1 ? "" : "s")} found";

                        // Show message when no data found
                        if (allData.Count == 0 ||
                            api.message?.ToLower().Contains("no payment data found") == true)
                        {
                            MessageBox.Show(
                                "No Data Found For Payment Details",
                                "Payment Details",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information
                            );
                        }
                    }
                    
                    else
                    {
                        MessageBox.Show(
                            $"API Error — Status: {api?.status}, Message: {api?.message}"
                        );
                    }
                }
            }
            catch (JsonException ex)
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

        private void UpdateTotals(Totals t)
        {
            if (t == null) return;
            GrandRcPointsLabel.Content = t.recharge.ToString();
            GrandBonusPointsLabel.Content = t.bonus.ToString();
            GrandTotalLabel.Content = t.grandTotal.ToString();
        }

        // ─── Table / Pagination ───────────────────────────────────────────────────

        private void UpdateTable()
        {
            paymentDetailsTable.ItemsSource = null;
            RecordCountText.Text = "No records found";
            if (allData.Count == 0)
            {
                paymentDetailsTable.ItemsSource = null;
                PageInfoText.Text = "Page 0 / 0";
                return;
            }

            int totalPages = (int)Math.Ceiling(allData.Count / (double)ItemsPerPage);
            if (currentPage > totalPages) currentPage = totalPages;

            int start = (currentPage - 1) * ItemsPerPage;
            int count = Math.Min(ItemsPerPage, allData.Count - start);

            paymentDetailsTable.ItemsSource = allData
                .GetRange(start, count)
                .Select((d, i) => new
                {
                    SNo = start + i + 1,
                    d.UID,
                    d.planId,
                    d.rechargeType,
                    paymentMode = d.payment_mode,
                    d.rcPoints,
                    d.bonusPoints,
                    totalPoints = (d.rcPoints ?? 0) + (d.bonusPoints ?? 0),
                    rechargeDate = d.created_at
                })
                .ToList();

            PageInfoText.Text = $"Page {currentPage} / {totalPages}";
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
            paymentModeComboBox.SelectedIndex = 0;   // "All"
            FetchData();
        }

        // ─── Models ──────────────────────────────────────────────────────────────

        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public DataBody data { get; set; }
        }

        public class DataBody
        {
            public List<PaymentRecord> list { get; set; }
            public Totals totals { get; set; }
        }

        public class PaymentRecord
        {
            public int id { get; set; }

            public string UID { get; set; }

            public string rechargeType { get; set; }

            public string planId { get; set; }

            public int? rcPoints { get; set; }

            public int? bonusPoints { get; set; }

            public int? totalPoints { get; set; }

            public string amount { get; set; }

            public string payment_mode { get; set; }

            public string created_at { get; set; }
        }

        public class Totals
        {
            public int recharge { get; set; }
            public int bonus { get; set; }
            public int grandTotal { get; set; }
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

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
            => Navigate(() => new PremiumCustomers(Username, Role));

        private void RouteToCardDetails(object sender, RoutedEventArgs e)
            => Navigate(() => new CardDetails(Username, Role));

        private void RouteToGameRefund(object sender, RoutedEventArgs e)
            => Navigate(() => new GameRefund(Username, Role));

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

        private void RouteToManageUsers(object sender, RoutedEventArgs e)
            => Navigate(() => new ManageUsers(Username, Role));

        private void RouteToSettings(object sender, RoutedEventArgs e)
            => Navigate(() => new Settings(Username, Role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
            => Navigate(() => new Login());
    }
}