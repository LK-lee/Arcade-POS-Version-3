using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Windows.Input;
using System.Linq;
using System.IO;
using System.Windows.Media.Imaging;

namespace arcadeAdminPanel
{
    public partial class RechargePlans : Window
    {

        private static readonly HttpClient httpClient = new HttpClient();
        private List<RechargePlan> allData = new List<RechargePlan>();
        private int currentPage = 1;
        private const int itemsPerPage = 10;
        private string Username;
        private string Role;

        public RechargePlans(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting} {Username}";
            DataContext = this; // Set DataContext for binding
            FetchData(); // Load data into the table
            GetDomainNameFromFile();
            LoadImage();
        }

        // Helper method to get greeting based on system time
        private string GetGreeting()
        {
            var currentHour = DateTime.Now.Hour;

            if (currentHour >= 5 && currentHour < 12)
                return "Good Morning";
            else if (currentHour >= 12 && currentHour < 17)
                return "Good Afternoon";
            else if (currentHour >= 17 && currentHour < 21)
                return "Good Evening";
            else
                return "Good Night";
        }

        private void LoadImage()
        {
            string logoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");
            if (File.Exists(logoPath))
            {
                LogoImage.Source = new BitmapImage(new Uri(logoPath));
            }
            else
            {
                LogoImage.Source = new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
            }
        }


        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (File.Exists(filePath))
                {
                    string domainName = File.ReadAllText(filePath);  // Synchronous version
                    return domainName.Trim();
                }
                else
                {
                    throw new FileNotFoundException("Secret file not found.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name from secret file: {ex.Message}");
                return string.Empty;
            }
        }
        private async void FetchData()
        {
            try
            {
                // Read the domain name from the secret file synchronously
                string domainName = GetDomainNameFromFile();  // No 'await' here since the method is synchronous
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing or invalid in the secret file.");
                   // await LogMessageAsync("Domain name is missing or invalid in the secret file.");
                    return ;
                }
                string liveApiUrl = $"https://{domainName}/index.php";
                using (HttpClient client = new HttpClient())
                {
                    var formData = new Dictionary<string, string>
                    {
                        { "action", "getPlans" },
                        { "userId", SessionManager.UserId.ToString() },
                        { "token", SessionManager.Token }
                    };

                    var content = new FormUrlEncodedContent(formData);

                    HttpResponseMessage response = await client.PostAsync(liveApiUrl, content);
                    response.EnsureSuccessStatusCode();

                    string responseBody = await response.Content.ReadAsStringAsync();

                    if (string.IsNullOrWhiteSpace(responseBody))
                    {
                        MessageBox.Show("The API returned an empty response.");
                        return;
                    }

                    try
                    {
                        var apiResponse = System.Text.Json.JsonSerializer.Deserialize<ApiResponse>(responseBody);

                        if (apiResponse != null && apiResponse.status == "success")
                        {
                            allData = apiResponse.data;
                            UpdateTable();
                        }
                        else
                        {
                            MessageBox.Show($"Failed to fetch data. API Status: {apiResponse?.status}, Message: {apiResponse?.message}");
                        }
                    }
                    catch (System.Text.Json.JsonException ex)
                    {
                        MessageBox.Show($"Invalid JSON response: {ex.Message}");
                    }
                }
            }
            catch (HttpRequestException httpEx)
            {
                MessageBox.Show($"HTTP Error: {httpEx.Message}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected Error: {ex.Message}");
            }
        }

        private void UpdateTable()
        {
            if (allData.Count == 0)
            {
                RechargePlansTable.ItemsSource = null;
                return;
            }

            int startIndex = (currentPage - 1) * itemsPerPage;
            int count = Math.Min(itemsPerPage, allData.Count - startIndex);

            if (startIndex >= allData.Count)
            {
                currentPage = Math.Max(1, currentPage - 1);
                UpdateTable();
                return;
            }

            var paginatedData = allData.GetRange(startIndex, count)
                .Select((data, index) => new
                {
                    SNo = startIndex + index + 1,
                    data.recharge_points,
                    data.new_card_bonus,
                    data.recharge_bonus,
                    data.planId // Add planId for binding
                }).ToList();

            RechargePlansTable.ItemsSource = paginatedData;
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

        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button != null)
            {
                string planId = button.Tag.ToString();

                var selectedPlan = GetRechargePlanById(planId);

                if (selectedPlan != null)
                {
                    PlanIdTextBox.Text = selectedPlan.planId;
                    RechargePointsTextBox.Text = selectedPlan.recharge_points.ToString();
                    NewCardBonusTextBox.Text = selectedPlan.new_card_bonus.ToString();
                    RechargeBonusTextBox.Text = selectedPlan.recharge_bonus.ToString();

                    // Show the EditRechargePlans form
                    EditRechargePlans.Visibility = Visibility.Visible;
                }
            }
        }

        
        
        
        
        
        // Fetch the recharge plan by planId
        private RechargePlan GetRechargePlanById(string planId)
        {
            return allData.FirstOrDefault(plan => plan.planId == planId);
        }

        // Updating Recharge Plans
        private async void UpdateButton_Click(object sender, RoutedEventArgs e)
        {
            // Validate that all fields contain valid numeric values
            if (!int.TryParse(RechargePointsTextBox.Text, out int rechargePoints) ||
                !int.TryParse(NewCardBonusTextBox.Text, out int newCardBonus) ||
                !int.TryParse(RechargeBonusTextBox.Text, out int rechargeBonus))
            {
                MessageBox.Show("Please enter valid numbers in all fields.");
                return;
            }

            // Prepare the data to send to the API for updating the plan
            var formData = new Dictionary<string, string>
            {
                { "action", "updatePlan" }, // ✅ FIXED
                { "userId", SessionManager.UserId.ToString() }, // ✅ int → string
                { "token", SessionManager.Token },

                { "planId", PlanIdTextBox.Text },
                { "recharge_points", RechargePointsTextBox.Text }, // ✅ FIXED
                { "new_card_bonus", NewCardBonusTextBox.Text },     // ✅ FIXED
                { "recharge_bonus", RechargeBonusTextBox.Text }     // ✅ FIXED
            };

            try
            {

                // Read the domain name from the secret file synchronously
                string domainName = GetDomainNameFromFile();  // No 'await' here since the method is synchronous
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing or invalid in the secret file.");
                    // await LogMessageAsync("Domain name is missing or invalid in the secret file.");
                    return;
                }
                string liveApiUrl = $"https://{domainName}/index.php";

                using (HttpClient client = new HttpClient())
                {
                    // Send a POST request to the API to update the plan
                    var content = new FormUrlEncodedContent(formData);
                    HttpResponseMessage response = await client.PostAsync(liveApiUrl, content);
                    response.EnsureSuccessStatusCode();

                    // Read the response from the API
                    string responseBody = await response.Content.ReadAsStringAsync();

                    if (string.IsNullOrWhiteSpace(responseBody))
                    {
                        MessageBox.Show("The API returned an empty response.");
                        return;
                    }

                    // Handle the response
                    var apiResponse = System.Text.Json.JsonSerializer.Deserialize<ApiResponse>(responseBody);
                    if (apiResponse != null && apiResponse.status == "success")
                    {
                        MessageBox.Show(apiResponse.message); // ✅ show backend message

                        EditRechargePlans.Visibility = Visibility.Collapsed;
                        FetchData();
                    }
                    else
                    {
                        MessageBox.Show($"Failed to update recharge plan. Message: {apiResponse?.message}");
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                MessageBox.Show($"HTTP Error: {ex.Message}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected Error: {ex.Message}");
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            RechargePlansTable.Visibility = Visibility.Visible;
            EditRechargePlans.Visibility = Visibility.Collapsed;
        }











     

        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public List<RechargePlan> data { get; set; }
        }
        public class RechargePlan
        {
            public int id { get; set; }
            public string planId { get; set; }
            public int recharge_points { get; set; }   // ✅ change
            public int new_card_bonus { get; set; }    // ✅ change
            public int recharge_bonus { get; set; }    // ✅ change
            public string created_at { get; set; }
        }




















        //Navigation Routes

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                this.DragMove();
            }
        }
        private void RouteToDashboard(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                MainWindow RouteToDashboardWindow = new MainWindow(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToDashboardWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToCardDetails(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                CardDetails RouteToCardDetailsWindow = new CardDetails(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToCardDetailsWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToNewCard(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                NewCard RouteToNewCardWindow = new NewCard(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToNewCardWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }

        private void RouteToCardReplacement(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                CardReplacement RouteToCardReplacement = new CardReplacement(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToCardReplacement.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToRecharge(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                Recharge RouteToRechargeWindow = new Recharge(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToRechargeWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToGameInfo(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                GameInfo RouteToGameInfoWindow = new GameInfo(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToGameInfoWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }

        private void RouteToGameRefund(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                GameRefund RouteToGameRefundWindow = new GameRefund(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToGameRefundWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToPaymentDetails(Object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                PaymentDetails RouteToPaymentDetailsWindow = new PaymentDetails(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToPaymentDetailsWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                PremiumCustomers RouteToPremiumCustomers = new PremiumCustomers(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToPremiumCustomers.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToManageUsers(Object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                ManageUsers RouteToManageUsersWindow = new ManageUsers(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToManageUsersWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void RouteToSettings(Object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                Settings RouteToSettingsWindow = new Settings(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToSettingsWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
               
                // Create an instance of the NewCard window
                Login RouteToLoginWindow = new Login();

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToLoginWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }

    }
}

