using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;

namespace arcadeAdminPanel
{
    public partial class GameRefund : Window
    {
        #region Fields

        private string Username;
        private string Role;

        private readonly string secretPortFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Arcard", "SecureKey", "secretPort.txt");

        private SerialPort _serialPort;
        private StringBuilder _rfidBuffer = new StringBuilder();
        private bool _isScanningMode = false;
        private DateTime _lastScanTime = DateTime.MinValue;
        private string _lastUID = "";
        private string _scannedUID = "";

        // Pagination
        private List<GameRowViewModel> _allGameRows = new List<GameRowViewModel>();
        private int _currentPage = 1;
        private const int PageSize = 8;

        #endregion

        #region Constructor

        public GameRefund(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;

            Login_userText.Text = $"{GetGreeting()}, {Username}";
            ImageLoad();
            HideMenusByUser();
        }

        #endregion

        #region Helpers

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
                if (File.Exists(filePath))
                    return File.ReadAllText(filePath).Trim();
                throw new FileNotFoundException("Secret file not found.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name: {ex.Message}");
                return string.Empty;
            }
        }

        private void ImageLoad()
        {
            var imagePaths = new Dictionary<string, Image>
            {
                { "funtimelogo", LogoImage },
                { "swipeCard-1",  SwipeImage }
            };
            foreach (var entry in imagePaths)
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", $"{entry.Key}.png");
                entry.Value.Source = File.Exists(path)
                    ? new BitmapImage(new Uri(path))
                    : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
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

        private void SetStatus(string msg, bool isError = false)
        {
            lblFormStatus.Text = msg;
            lblFormStatus.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(0xff, 0x6b, 0x6b))
                : new SolidColorBrush(Color.FromRgb(0x7e, 0xc8, 0xe3));
        }

        #endregion

        #region Pagination

        private int TotalPages => (int)Math.Ceiling(_allGameRows.Count / (double)PageSize);

        private void RenderPage(int page)
        {
            if (_allGameRows.Count == 0)
            {
                dgGames.ItemsSource = null;
                pnlPagination.Visibility = Visibility.Collapsed;
                return;
            }

            _currentPage = Math.Max(1, Math.Min(page, TotalPages));

            var pageRows = _allGameRows
                .Skip((_currentPage - 1) * PageSize)
                .Take(PageSize)
                .ToList();

            dgGames.ItemsSource = pageRows;

            // Show / hide pagination
            pnlPagination.Visibility = _allGameRows.Count > PageSize
                ? Visibility.Visible
                : Visibility.Collapsed;

            lblPageInfo.Text = $"Page {_currentPage} of {TotalPages}";
            btnPrev.IsEnabled = _currentPage > 1;
            btnNext.IsEnabled = _currentPage < TotalPages;
        }

        private void PrevPage_Click(object sender, RoutedEventArgs e) => RenderPage(_currentPage - 1);
        private void NextPage_Click(object sender, RoutedEventArgs e) => RenderPage(_currentPage + 1);

        #endregion

        #region Serial Port / Scan

        private void ScanCard_Click(object sender, RoutedEventArgs e)
        {
            ResetAll();
            pnlScanning.Visibility = Visibility.Visible;
            lblScannerStatus.Content = "Waiting for Scan…";
            lblScannerStatus.Foreground = Brushes.White;
            _isScanningMode = true;
            ConnectToPort();
        }

        private void CancelScan_Click(object sender, RoutedEventArgs e)
        {
            _isScanningMode = false;
            ClosePort();
            pnlScanning.Visibility = Visibility.Collapsed;
        }

        private void ConnectToPort()
        {
            try
            {
                if (!File.Exists(secretPortFilePath))
                {
                    MessageBox.Show("Port settings file not found.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string[] parts = File.ReadAllText(secretPortFilePath).Trim().Split(',');
                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out int baud) || baud <= 0)
                {
                    MessageBox.Show("Invalid data in secretPort.txt.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (_serialPort != null && _serialPort.IsOpen)
                    _serialPort.Close();

                _serialPort = new SerialPort
                {
                    PortName = parts[0].Trim(),
                    BaudRate = baud,
                    Parity = Parity.None,
                    DataBits = 8,
                    StopBits = StopBits.One,
                    Handshake = Handshake.None,
                    ReadTimeout = 100,
                    Encoding = Encoding.ASCII
                };
                _serialPort.DataReceived += SerialPort_DataReceived;
                _serialPort.Open();
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("Access denied. Close other programs using the port.",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (IOException ex)
            {
                MessageBox.Show($"Port I/O error: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected error: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (!_isScanningMode) return;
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
                        await ProcessScannedUID(uid);
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine($"RFID Error: {ex.Message}"); }
        }

        private async Task ProcessScannedUID(string uid)
        {
            Dispatcher.Invoke(() =>
            {
                lblScannerStatus.Content = "Card detected…";
                lblScannerStatus.Foreground = Brushes.DeepSkyBlue;
            });

            var result = await CheckCardViaAPI(uid);

            if (result?.status == "success" && result.data?.exists == true)
            {
                Dispatcher.Invoke(() =>
                {
                    lblScannerStatus.Content = "Card Accepted!";
                    lblScannerStatus.Foreground = Brushes.LightGreen;
                });
                await Task.Delay(700);
                _isScanningMode = false;
                ClosePort();

                Dispatcher.Invoke(() =>
                {
                    _scannedUID = uid;
                    txt_uid.Text = uid;
                    lblScanStatus.Text = $"✔  Card scanned: {uid}";
                    lblScanStatus.Foreground = new SolidColorBrush(Colors.LightGreen);
                    pnlScanning.Visibility = Visibility.Collapsed;
                });

                await LoadCustomerGames(uid);
            }
            else
            {
                Dispatcher.Invoke(() =>
                {
                    lblScannerStatus.Content = result == null ? "API Error. Try again." : "Card not registered!";
                    lblScannerStatus.Foreground = Brushes.OrangeRed;
                });
                await Task.Delay(2000);
                Dispatcher.Invoke(() =>
                {
                    lblScannerStatus.Content = "Waiting for Scan…";
                    lblScannerStatus.Foreground = Brushes.White;
                });
            }
        }

        private async Task<CheckCardResponse> CheckCardViaAPI(string uid)
        {
            try
            {
                string domain = GetDomainNameFromFile();

                var form = new Dictionary<string, string>
        {
            { "action", "checkNewCard" },
            { "new_uid", uid },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                using (var client = new HttpClient())
                {
                    var res = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(form));

                    string json = await res.Content.ReadAsStringAsync();

                    return JsonConvert.DeserializeObject<CheckCardResponse>(json);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"CheckCard: {ex.Message}");
                return null;
            }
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

        #endregion

        #region Load Customer Games

        private async Task LoadCustomerGames(string uid)
        {
            Dispatcher.Invoke(() =>
            {
                SetStatus("Loading game history…");
                pnlCustomerGames.Visibility = Visibility.Collapsed;
            });

            var result = await GetCustomerGamesViaAPI(uid);

            Dispatcher.Invoke(() =>
            {
                if (result == null || result.status != "success" || result.data == null)
                {
                    SetStatus(result?.message ?? "Failed to fetch customer games.", isError: true);
                    return;
                }

                var cust = result.data.customer;
                txt_cust_name.Text = cust?.candName ?? "—";
                txt_contact.Text = cust?.contactNo ?? "—";
                txt_balance.Text = cust?.totalPoints_balance.ToString("N0") ?? "—";

                // Build ALL rows with global S.No
                _allGameRows = (result.data.games ?? new List<GameRecord>())
                    .Select((g, idx) => new GameRowViewModel
                    {
                        SNo = idx + 1,
                        play_id = g.play_id,
                        gameId = g.gameId,
                        gameName = g.gameName,
                        spentPoints = g.spentPoints,
                        gameStartDate = g.gameStartDate,
                        created_at = g.created_at,
                        is_refunded = g.status == "refunded",
                        CanRefund = g.status != "refunded"
                    })
                    .ToList();

                _currentPage = 1;
                RenderPage(1);

                int eligible = _allGameRows.Count(r => r.CanRefund);
                SetStatus($"{_allGameRows.Count} record(s) found — {eligible} eligible for refund.");
                pnlCustomerGames.Visibility = Visibility.Visible;
            });
        }

        private async Task<CustomerGamesResponse> GetCustomerGamesViaAPI(string uid)
        {
            try
            {
                string domain = GetDomainNameFromFile();

                var form = new Dictionary<string, string>
        {
            { "action", "GET_CUSTOMER_GAMES" },
            { "uid", uid },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                using (var client = new HttpClient())
                {
                    var res = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(form));

                    string json = await res.Content.ReadAsStringAsync();

                    return JsonConvert.DeserializeObject<CustomerGamesResponse>(json);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"GetCustomerGames: {ex.Message}");
                return null;
            }
        }

        #endregion

        #region Refund

        private async void RefundRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;

            if (btn == null || !(btn.Tag is int))
                return;

            int playId = (int)btn.Tag;

            var row = _allGameRows.FirstOrDefault(r => r.play_id == playId);
            if (row == null) return;

            var confirm = MessageBox.Show(
                $"Process refund for S.No {row.SNo}?\n\n" +
                $"Game: {row.gameName}\nPoints to Refund: {row.spentPoints}\n\n" +
                "This action cannot be undone.",
                "Confirm Refund",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes) return;

            btn.IsEnabled = false;
            SetStatus($"Processing refund for {row.gameName} (Play ID {playId})…");

            await SubmitRefundAsync(_scannedUID, playId);
        }


        private async Task SubmitRefundAsync(string uid, int playId)
        {
            try
            {
                string domain = GetDomainNameFromFile();

                var form = new Dictionary<string, string>
        {
            { "action", "REFUND_GAME" },
            { "play_id", playId.ToString() },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                using (var client = new HttpClient())
                {
                    var res = await client.PostAsync(
                        $"https://{domain}/index.php",
                        new FormUrlEncodedContent(form));

                    string json = await res.Content.ReadAsStringAsync();

                    var result = JsonConvert.DeserializeObject<RefundGameResponse>(json);

                    if (result != null && result.status == "success")
                    {
                        MessageBox.Show(
                            "Refund Successful!\n\n" +
                            "Card UID: " + result.data.uid + "\n" +
                            "Play ID: " + result.data.play_id + "\n" +
                            "Points Returned: " + result.data.refund_points,
                            "Refund Complete",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);

                        // Reload data
                        await LoadCustomerGames(uid);
                    }
                    else
                    {
                        SetStatus(
                            result != null
                                ? result.message
                                : "Refund failed. Please try again.",
                            true);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Error: " + ex.Message,
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        #endregion

        #region UI Resets

        private void BackToScan_Click(object sender, RoutedEventArgs e) => ResetAll();

        private void ResetAll()
        {
            _scannedUID = "";
            _rfidBuffer.Clear();
            _allGameRows.Clear();
            _currentPage = 1;

            txt_uid.Text = "—";
            txt_cust_name.Text = "—";
            txt_contact.Text = "—";
            txt_balance.Text = "—";

            lblScanStatus.Text = "No card scanned yet";
            lblScanStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x4a, 0x7a, 0x9b));
            lblFormStatus.Text = "";

            dgGames.ItemsSource = null;
            pnlCustomerGames.Visibility = Visibility.Collapsed;
            pnlScanning.Visibility = Visibility.Collapsed;
            pnlPagination.Visibility = Visibility.Collapsed;
        }

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();
        }

        #endregion

        #region Navigation

        private void BackButton_Click(object sender, RoutedEventArgs e) => Navigate(() => new MainWindow(Username, Role));
        private void RouteToDashboard(object sender, RoutedEventArgs e) => Navigate(() => new MainWindow(Username, Role));
        private void RouteToCardDetails(object sender, RoutedEventArgs e) => Navigate(() => new CardDetails(Username, Role));
        private void RouteToNewCard(object sender, RoutedEventArgs e) => Navigate(() => new NewCard(Username, Role));
        private void RouteToCardReplacement(object sender, RoutedEventArgs e) => Navigate(() => new CardReplacement(Username, Role));
        private void RouteToRechargePlans(object sender, RoutedEventArgs e) => Navigate(() => new RechargePlans(Username, Role));
        private void RouteToRecharge(object sender, RoutedEventArgs e) => Navigate(() => new Recharge(Username, Role));
        private void RouteToGameInfo(object sender, RoutedEventArgs e) => Navigate(() => new GameInfo(Username, Role));
        private void RouteToPaymentDetails(object sender, RoutedEventArgs e) => Navigate(() => new PaymentDetails(Username, Role));
        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e) => Navigate(() => new PremiumCustomers(Username, Role));
        private void RouteToManageUsers(object sender, RoutedEventArgs e) => Navigate(() => new ManageUsers(Username, Role));
        private void RouteToSettings(object sender, RoutedEventArgs e) => Navigate(() => new Settings(Username, Role));
        private void LogoutButton_Click(object sender, RoutedEventArgs e) => Navigate(() => new Login());

        private void Navigate(Func<Window> factory)
        {
            ClosePort();
            try { factory().Show(); this.Close(); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        #endregion

        #region Models

        public class GameRowViewModel
        {
            public int SNo { get; set; }
            public int play_id { get; set; }
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int spentPoints { get; set; }
            public string gameStartDate { get; set; }
            public string created_at { get; set; }
            public bool is_refunded { get; set; }
            public bool CanRefund { get; set; }
        }

        public class CustomerGamesResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public CustomerGamesData data { get; set; }
        }
        public class CustomerGamesData
        {
            public CustomerInfo customer { get; set; }
            public List<GameRecord> games { get; set; }
        }
        public class CustomerInfo
        {
            public int id { get; set; }
            public string uid { get; set; }
            public string candName { get; set; }
            public string contactNo { get; set; }
            public int totalPoints_balance { get; set; }
        }
        public class GameRecord
        {
            public int play_id { get; set; }
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int spentPoints { get; set; }
            public int rewardPoints { get; set; }
            public string status { get; set; }
            public string gameStartDate { get; set; }
            public string gameEndDate { get; set; }
            public string created_at { get; set; }
        }

        public class RefundGameResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public RefundGameData data { get; set; }
        }
        public class RefundGameData
        {
            public string uid { get; set; }
            public int play_id { get; set; }
            public int refund_points { get; set; }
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

        #endregion
    }
}