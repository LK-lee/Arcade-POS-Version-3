using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Xml.Linq;



namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for GameInfo.xaml
    /// </summary>
    public partial class GameInfo : Window
    {

        //private static readonly HttpClient httpClient = new HttpClient();
        private List<GameinfoTablesData> allData = new List<GameinfoTablesData>();
        private int currentPage = 1;
        private const int itemsPerPage = 10;
        private string Username;
        private string Role;

        public GameInfo(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting} {Username}";
            FetchGameId(); // Call the function when the form loads
            DataContext = this; // Set DataContext for binding
            FetchData(); // Load data into the table
            LoadImage();
            GetDomainNameFromFile();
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

        // Game info datatable Fetch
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
                    return;
                }
                if (string.IsNullOrEmpty(SessionManager.Token) || SessionManager.UserId <= 0)
                {
                    MessageBox.Show("Session expired. Please login again.");
                    return;
                }
                string liveApiUrl = $"https://{domainName}/index.php";

                using (HttpClient client = new HttpClient())
                {
                    var formData = new Dictionary<string, string>
                    {
                        { "action", "getGames" },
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
                        var apiResponse = JsonConvert.DeserializeObject<ApiResponse>(responseBody);

                        if (apiResponse != null && apiResponse.status == "success" && apiResponse.data != null)
                        {
                            allData = apiResponse.data;
                            UpdateTable();
                        }
                        else
                        {
                            MessageBox.Show($"API Error: {apiResponse?.message}");
                        }
                    }
                    catch (Exception ex)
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
            if (allData == null || allData.Count == 0)
            {
                gameInfoTable.ItemsSource = null;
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
                    data.gameName,
                    data.gameId,
                    data.cost,
                    data.GameType,
                    data.gameTime,
                    Status = data.status == 1 ? "Active" : "Inactive"
                }).ToList();

            gameInfoTable.ItemsSource = paginatedData;
        }

        // Pagination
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

        // Api Response
        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public List<GameinfoTablesData> data { get; set; }
        }
        // Bind the Api datat to the table
        public class GameinfoTablesData
        {
            public string gameId { get; set; }
            public string gameName { get; set; }
            public int cost { get; set; }
            public string GameType { get; set; }
            public string gameTime { get; set; }
            public int status { get; set; }
        }
        public class GameIdResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public GameIdData data { get; set; }
        }

        public class GameIdData
        {
            public string GID { get; set; }
        }

        // Hiding the table and opening the add game
        private void AddGameButton_Click(object sender, RoutedEventArgs e)
        {
            // Hide GameDetailsTable and show AddGameInfo
            GameDetailsTable.Visibility = Visibility.Collapsed;
            AddGameInfo.Visibility = Visibility.Visible;
        }

    

        private void EditButton(object sender, RoutedEventArgs e)
        {
            GameDetailsTable.Visibility = Visibility.Collapsed;
            EditGameInfo.Visibility = Visibility.Visible;    
            
        }
        private void backToDGameInfo(object sender, RoutedEventArgs e)
        {
            EditGameInfo.Visibility = Visibility.Collapsed;
            GameDetailsTable.Visibility = Visibility.Visible;
        }

        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            Button editButton = sender as Button;
            string gameId = editButton?.Tag?.ToString();

            if (string.IsNullOrEmpty(gameId))
            {
                MessageBox.Show("Game ID is invalid.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var selectedGame = allData.FirstOrDefault(game => game.gameId == gameId);

            if (selectedGame == null)
            {
                MessageBox.Show("Game not found. Please try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // Populate fields
            PopulateGameDetails(selectedGame);

            // Show the EditGameInfo form
            EditGameInfo.Visibility = Visibility.Visible;
            GameDetailsTable.Visibility = Visibility.Collapsed;
        }

        private void PopulateGameDetails(GameinfoTablesData selectedGame)
        {
            editGameId.Text = selectedGame.gameId;
            editGameName.Text = selectedGame.gameName;
            editGameCost.Text = selectedGame.cost.ToString();

            // Set Game Status
            editcbGameStatus.SelectedItem = GetGameStatusComboBoxItem(selectedGame.status);


            // Handle gamePeriod conversion
            SetTimePeriod(selectedGame.gameTime);

            // Set Output Type
            SetOutputType(selectedGame.GameType);
        }

        private ComboBoxItem GetGameStatusComboBoxItem(int status)
        {
            return editcbGameStatus.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Content.ToString() == (status == 1 ? "Active" : "Inactive"));
        }

        private void SetTimePeriod(string gameTime)
        {
            if (decimal.TryParse(gameTime, out decimal time))
            {
                editTimePeriod.Text = ((int)time).ToString();
            }
            else
            {
                editTimePeriod.Text = "1";
            }
        }

        private void SetOutputType(string gameType)
        {
            if (gameType == "MANUAL")
            {
                editcbOutputType.SelectedIndex = 0; // Trigger Manage
                editspTimePeriod.Visibility = Visibility.Collapsed;
            }
            else if (gameType == "TIME")
            {
                editcbOutputType.SelectedIndex = 1; // Time Manage
                editspTimePeriod.Visibility = Visibility.Visible;
            }
        }
        private void GameTypeSelected(object sender, SelectionChangedEventArgs e)
        {
            if (e.AddedItems.Count == 0) return;

            if (e.AddedItems[0] is ComboBoxItem selectedItem)
            {
                string selectedOutputType = selectedItem.Content?.ToString() ?? string.Empty;
                HandleGameTypeSelection(selectedOutputType);
            }
        }
        private void HandleGameTypeSelection(string selectedOutputType)
        {
            // Validate selection
            if (string.IsNullOrWhiteSpace(selectedOutputType))
            {
                MessageBox.Show("Please select a valid Output Type.", "Selection Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Handle based on selection
            switch (selectedOutputType)
            {
                case "Time Manage":
                    editspTimePeriod.Visibility = Visibility.Visible;
                    if (string.IsNullOrEmpty(editTimePeriod.Text.Trim()) || editTimePeriod.Text == "0")
                    {
                        editTimePeriod.Text = "1"; // Set default value
                    }
                    break;

                case "Trigger Manage":
                    editspTimePeriod.Visibility = Visibility.Collapsed;
                    editTimePeriod.Text = "0"; // safe default
                    break;

                default:
                    MessageBox.Show("Invalid selection. Please choose a valid Output Type.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    break;
            }
        }
        private void TextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // Allow only numeric input
            e.Handled = !int.TryParse(e.Text, out _);
        }
        private async void UpdateButton_Click(object sender, RoutedEventArgs e)
        {
            Button updateButton = sender as Button;
            if (updateButton != null)
            {
                updateButton.IsEnabled = false; // Disable button to prevent multiple clicks
            }

            try
            {
                if (!AreFieldsValid())
                {
                    MessageBox.Show("Please fill all required fields.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var formData = CreateFormData();

                // Debugging message (optional)
                // MessageBox.Show($"Sending the following data:\n{string.Join("\n", formData.Select(f => $"{f.Key}: {f.Value}"))}", "Data to be sent", MessageBoxButton.OK, MessageBoxImage.Information);

                bool updateSuccess = await UpdateGameDetailsAsync(formData);
                if (updateSuccess)
                {
                    MessageBox.Show("Game updated successfully.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    RTGI();
                }
                else
                {
                    MessageBox.Show("Failed to update game.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (updateButton != null)
                {
                    await Task.Delay(2000); // Optional delay for smoother UX
                    updateButton.IsEnabled = true; // Re-enable button
                }
            }
        }

        private bool AreFieldsValid()
        {
            return !string.IsNullOrEmpty(editGameName.Text) &&
                   !string.IsNullOrEmpty(editGameCost.Text) &&
                   editcbGameStatus.SelectedIndex != -1 &&
                   editcbOutputType.SelectedIndex != -1;
        }
        private Dictionary<string, string> CreateFormData()
        {
            var gameStatus = ((ComboBoxItem)editcbGameStatus.SelectedItem).Content.ToString() == "Active" ? 1 : 0;

            string typeOfGame = string.Empty;
            string timeValue = "0"; // default for MANUAL (as per new backend)

            if (editcbOutputType.SelectedItem is ComboBoxItem selectedItem)
            {
                string selectedOutputType = selectedItem.Content.ToString();

                if (selectedOutputType == "Trigger Manage")
                {
                    typeOfGame = "MANUAL";
                    timeValue = "0"; // ✅ correct now (backend supports it)
                }
                else if (selectedOutputType == "Time Manage")
                {
                    typeOfGame = "TIME";
                    timeValue = editTimePeriod.Text;
                }
                else
                {
                    MessageBox.Show("Invalid selection for Output Type.");
                    return null;
                }
            }
            else
            {
                MessageBox.Show("Please select Output Type.");
                return null;
            }

                    return new Dictionary<string, string>
            {
                { "action", "updateGame" },
                { "token", SessionManager.Token },
                { "userId", SessionManager.UserId.ToString() },

                { "gameId", editGameId.Text },
                { "gameName", editGameName.Text },
                { "cost", editGameCost.Text },
                { "type", typeOfGame },
                { "time", timeValue }, // ✅ FIXED
                { "status", gameStatus.ToString() } // ✅ comma fixed
            };
        }
        // This is Update
        private async Task<bool> UpdateGameDetailsAsync(Dictionary<string, string> formData)
        {
            using (var client = new HttpClient())
            {
                try
                {
                    // Read the domain name from the secret file synchronously
                    string domainName = GetDomainNameFromFile();  // No 'await' here since the method is synchronous
                    if (string.IsNullOrEmpty(domainName))
                    {
                        MessageBox.Show("Domain name is missing or invalid in the secret file.");
                        // await LogMessageAsync("Domain name is missing or invalid in the secret file.");
                       
                    }
                    if (string.IsNullOrEmpty(SessionManager.Token) || SessionManager.UserId <= 0)
                    {
                        MessageBox.Show("Session expired. Please login again.");
                        return false;
                    }
                    string liveApiUrl = $"https://{domainName}/index.php";

                    var content = new FormUrlEncodedContent(formData);
                    HttpResponseMessage response = await client.PostAsync(liveApiUrl, content);

                    if (!response.IsSuccessStatusCode)
                        return false;

                    var responseContent = await response.Content.ReadAsStringAsync();
                   var result = JsonConvert.DeserializeObject<dynamic>(responseContent);

                    if (result.status == "success")
                    {
                        //MessageBox.Show(result.message.ToString());
                        return true;
                    }
                    else
                    {
                        MessageBox.Show(result.message.ToString()); // 🔥 ADD THIS
                    }
                    return false;
                }
            catch (Exception ex)
            {
                MessageBox.Show($"Error occurred while updating game: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }
    }









        // Game id Api Fetch
        private async void FetchGameId()
        {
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
                string apiUrl = $"https://{domainName}/index.php";

                var formData = new Dictionary<string, string>
                {
                    { "action", "getNextGameId" }
                };

                using (HttpClient client = new HttpClient())
                {
                    var content = new FormUrlEncodedContent(formData);
                    HttpResponseMessage response = await client.PostAsync(apiUrl, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string responseString = await response.Content.ReadAsStringAsync();

                        // Parse the JSON response
                        var result = JsonConvert.DeserializeObject<GameIdResponse>(responseString);

                        if (result?.status == "success")
                        {
                            txtGameId.Text = result.data.GID;
                        }
                        else
                        {
                            MessageBox.Show("Failed to fetch Game ID: " + result?.message);
                        }
                    }
                    else
                    {
                        MessageBox.Show("API call failed with status: " + response.StatusCode);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("An error occurred: " + ex.Message);
            }
        }

        // this will hide and triiger the time period textbox
        private void CbOutputType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Ensure at least one item is selected
            if (e.AddedItems.Count > 0 && e.AddedItems[0] is ComboBoxItem selectedItem)
            {
                // Show the TimePeriod StackPanel only if "Time Manage" is selected
                if (selectedItem.Content.ToString() == "Time Manage")
                {
                    spTimePeriod.Visibility = Visibility.Visible;
                    
                }
                else
                {
                    spTimePeriod.Visibility = Visibility.Collapsed;
                    
                }
            }
        }
        // Validation for Numeric Input (Game Cost & Time Period)


        // Event handler for Submit Button Click Insert
        private async void SubmitButton_Click(object sender, RoutedEventArgs e)
        {
            Button submitButton = sender as Button;
            if (submitButton != null)
            {
                submitButton.IsEnabled = false; // Disable button to prevent multiple clicks
            }

            try
            {
                if (string.IsNullOrEmpty(SessionManager.Token) || SessionManager.UserId <= 0)
                {
                    MessageBox.Show("Session expired. Please login again.");
                    return;
                }
                // Validate Game Name
                if (string.IsNullOrWhiteSpace(txtGameName.Text))
                {
                    MessageBox.Show("Please enter a valid Game Name.");
                    return;
                }

                // Validate Game Cost (numeric input, max 4 digits)
                if (string.IsNullOrWhiteSpace(txtGameCost.Text) || !int.TryParse(txtGameCost.Text, out int gameCost) || gameCost <= 0 || txtGameCost.Text.Length > 4)
                {
                    MessageBox.Show("Please enter a valid Game Cost (up to 4 digits).");
                    return;
                }

                // Validate Game Status (Active or Inactive)
                if (cbGameStatus.SelectedItem == null)
                {
                    MessageBox.Show("Please select Game Status.");
                    return;
                }

                var gameStatus = ((ComboBoxItem)cbGameStatus.SelectedItem).Content.ToString() == "Active" ? 1 : 0;

                // Validate Output Type
                if (cbOutputType.SelectedItem == null)
                {
                    MessageBox.Show("Please select Output Type.");
                    return;
                }

                // Determine the type of game based on the selected Output Type
                string typeOfGame = string.Empty;
                var selectedOutputType = ((ComboBoxItem)cbOutputType.SelectedItem).Content.ToString();

                if (selectedOutputType == "Time Manage")
                {
                    typeOfGame = "TIME";
                }
                else if (selectedOutputType == "Trigger Manage")
                {
                    typeOfGame = "MANUAL";
                }

                // Validate Time Period (if visible)
                int timePeriod = 0;
                if (spTimePeriod.Visibility == Visibility.Visible)
                {
                    if (string.IsNullOrWhiteSpace(txtTimePeriod.Text) || !int.TryParse(txtTimePeriod.Text, out timePeriod) || timePeriod <= 0 || txtTimePeriod.Text.Length > 2)
                    {
                        MessageBox.Show("Please enter a valid Time Period (up to 2 digits).");
                        return;
                    }
                }
                string timeValue = "1";

                if (typeOfGame == "TIME")
                {
                    timeValue = txtTimePeriod.Text;
                }
                // Prepare Form Data for API Call
                var formData = new Dictionary<string, string>
                {
                    { "action", "addGame" },
                    { "token", SessionManager.Token },
                    { "userId", SessionManager.UserId.ToString() },
                    { "gameId", txtGameId.Text },
                    { "gameName", txtGameName.Text },
                    { "cost", txtGameCost.Text },
                    { "type", typeOfGame },
                    { "time", timeValue },
                    { "status", gameStatus.ToString() }
                };

                // Read the domain name from the secret file synchronously
                string domainName = GetDomainNameFromFile();  // No 'await' here since the method is synchronous
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing or invalid in the secret file.");
                    return;
                }

                var apiUrl = $"https://{domainName}/index.php";

                // Send data to API 
                var response = await PostFormDataAsync(apiUrl, formData);

                // Handle API Response
                if (response.ContainsKey("status") && response["status"] == "success")
                {
                    MessageBox.Show("Game Details Saved Successfully!");

                    // After the message box is closed, route to the dashboard
                    RTGI();
                }
                else
                {
                    MessageBox.Show("Error: " + response["message"]);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (submitButton != null)
                {
                    await Task.Delay(2000); // Optional delay for smoother UX
                    submitButton.IsEnabled = true; // Re-enable the button
                }
            }
        }


        // Method to Post Form Data and Get Response
        private async Task<Dictionary<string, string>> PostFormDataAsync(string url, Dictionary<string, string> formData)
        {
            var client = new HttpClient();
            var content = new FormUrlEncodedContent(formData);
            var response = await client.PostAsync(url, content);

            var responseContent = await response.Content.ReadAsStringAsync();

            var responseDict = new Dictionary<string, string>();

            if (response.IsSuccessStatusCode)
            {
                dynamic responseJson = JsonConvert.DeserializeObject(responseContent);

                responseDict["status"] = responseJson.status;
                responseDict["message"] = responseJson.message;
            }

            return responseDict;
        }











        private void backToDashbaord_Click(object sender, RoutedEventArgs e)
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
        private void RTGI()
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


    

        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                this.DragMove();
            }
        }
        //Dashboard Routes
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

        private void RouteToGameRefund(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                GameRefund RouteToGameRefundw = new GameRefund(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToGameRefundw.Show();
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


        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                RechargePlans RouteToRechargeOlansWindow = new RechargePlans(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToRechargeOlansWindow.Show();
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
        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                PremiumCustomers RTPC = new PremiumCustomers(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RTPC.Show();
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
