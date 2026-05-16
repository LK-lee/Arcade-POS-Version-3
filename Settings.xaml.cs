using System;
using System.Collections.Generic;
using System.IO; // For file handling (e.g., System.IO.Path)
using System.IO.Ports;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Net.Http;
using Newtonsoft.Json;




namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for Settings.xaml
    /// </summary>
    public partial class Settings : Window
    {
        private readonly string secretFilePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secret.txt");
        private readonly string secretPortFilePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secretPort.txt");

        private string Username;
        private string Role;
        public Settings(string Username, string Role)
        {
            InitializeComponent();
            this.Username = Username;
            this.Role = Role;
            string greeting = GetGreeting();
            Login_userText.Text = $"{greeting} {Username}";
            InitializeApp();
            LoadImage();
            LoadSavedSettings();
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

        private void InitializeApp()
        {
            string directoryPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey");

            // Ensure the directory exists
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath); // Create the directory if it doesn't exist
            }

            // Define the file path where the key will be saved
            string secretFilePath = System.IO.Path.Combine(directoryPath, "secret.txt");
            if (File.Exists(secretFilePath))
            {
                // Read the stored name
                string name = File.ReadAllText(secretFilePath);

                // Set name in input and make it readonly
                NameInput.Text = name;
                NameInput.IsReadOnly = true;
                SaveButton.IsEnabled = false;
            }
        }



        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secret.txt");

            try
            {
                if (File.Exists(filePath))
                {
                    string domainName = File.ReadAllText(filePath); // Synchronous version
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


        private void RefreshPorts()
        {
            cmbPorts.ItemsSource = SerialPort.GetPortNames(); // Fetch available COM ports
        }

        private void BtnRefreshPorts_Click(object sender, RoutedEventArgs e)
        {
            RefreshPorts();
        }

        private void cmbPorts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Enable Confirm button if both port and baud rate are selected
            btnConfirm.IsEnabled = cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null;
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null)
            {
                SaveSettings();
                string selectedPort = cmbPorts.SelectedItem.ToString();
                string selectedBaudRate = (cmbBaudRate.SelectedItem as ComboBoxItem)?.Content.ToString();

                if (selectedBaudRate != null)
                {
                    string dataToSave = $"{selectedPort},{selectedBaudRate}";

                    try
                    {
                        // Ensure directory exists before writing
                        string directoryPath = Path.GetDirectoryName(secretPortFilePath);
                        if (!string.IsNullOrEmpty(directoryPath) && !Directory.Exists(directoryPath))
                        {
                            Directory.CreateDirectory(directoryPath);
                        }

                        // Save the selected port and baud rate to the file
                        File.WriteAllText(secretPortFilePath, dataToSave);
                        //MessageBox.Show("Settings saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Error saving settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private void LoadSavedSettings()
        {
            if (File.Exists(secretPortFilePath))
            {
                try
                {
                    string savedData = File.ReadAllText(secretPortFilePath);
                    string[] parts = savedData.Split(',');

                    if (parts.Length == 2)
                    {
                        string savedPort = parts[0];
                        string savedBaudRate = parts[1];

                        // Refresh available ports
                        RefreshPorts();

                        // Set the saved port if it exists in the system
                        cmbPorts.SelectedItem = cmbPorts.Items.Cast<string>().FirstOrDefault(port => port == savedPort);

                        // Set the saved baud rate if it exists in the ComboBox
                        foreach (ComboBoxItem item in cmbBaudRate.Items)
                        {
                            if (item.Content.ToString() == savedBaudRate)
                            {
                                cmbBaudRate.SelectedItem = item;
                                break;
                            }
                        }

                        // Enable Confirm button if values are valid
                        btnConfirm.IsEnabled = cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error loading settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void SaveSettings()
        {
            try
            {
                if (cmbPorts.SelectedItem != null && cmbBaudRate.SelectedItem != null)
                {
                    string selectedPort = cmbPorts.SelectedItem.ToString();
                    string selectedBaudRate = (cmbBaudRate.SelectedItem as ComboBoxItem)?.Content.ToString();

                    if (selectedBaudRate != null)
                    {
                        // Save the settings to the file
                        File.WriteAllText(secretPortFilePath, $"{selectedPort},{selectedBaudRate}");

                        MessageBox.Show(" Port Settings successfully Saved!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                        // Reload settings to reflect changes
                        LoadSavedSettings();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }







































       // This is Opening the Modal of Change Password
        private void OpenChangePasswordModal(object sender, MouseButtonEventArgs e)
        {
            ChangePasswordOverlay.Visibility = Visibility.Visible;
            txtUsername.Text = Username;
        }
        // This is closing the Modal of Change Password
        private void CloseChangePasswordModal(object sender, RoutedEventArgs e)
        {
            ChangePasswordOverlay.Visibility = Visibility.Collapsed;
        }

        private async void UpdatePassword_Click(object sender, RoutedEventArgs e)
        {
            string emailText = txtUsername.Text.Trim();
            string newPassword = txtNewPassword.Password.Trim();
            string confirmPassword = txtConfirmPassword.Password.Trim();

            // Basic validation
            if (string.IsNullOrEmpty(emailText))
            {
                MessageBox.Show("Username / Email is required.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

           

            if (string.IsNullOrEmpty(newPassword) || string.IsNullOrEmpty(confirmPassword))
            {
                MessageBox.Show("Password fields cannot be empty.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (newPassword != confirmPassword)
            {
                MessageBox.Show("New Password and Confirm Password do not match.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Call main password update logic
            await UpdatePasswordMain(emailText, newPassword);
        }

        // Change Password API
        private async Task UpdatePasswordMain(string email, string newPassword)
        {
            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string apiUrl = $"https://{domainName}/getapis.php";

                var parameters = new Dictionary<string, string>
        {
            { "email", email },
            { "password", newPassword },
            { "action", "changepassword" }
        };

                using (HttpClient client = new HttpClient())
                {
                    var content = new FormUrlEncodedContent(parameters);
                    HttpResponseMessage httpResponse = await client.PostAsync(apiUrl, content);

                    if (!httpResponse.IsSuccessStatusCode)
                    {
                        MessageBox.Show("Server error while updating password.", "Error");
                        return;
                    }

                    string responseContent = await httpResponse.Content.ReadAsStringAsync();
                    ApiResponse response = JsonConvert.DeserializeObject<ApiResponse>(responseContent);

                    if (response.Status == "success")
                    {
                        MessageBox.Show(response.Message, "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                        ChangePasswordOverlay.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        MessageBox.Show(response.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }














        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                this.DragMove();
            }
        }

        // Dashboard Route

        private void RouteToDashboard(Object sender, RoutedEventArgs e)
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

        private void RouteToCardReplacement(object s, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                CardReplacement RCP = new CardReplacement(Username, Role);
                // Close the current window (optional)
                this.Close();

                // Show the new window
                RCP.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        //=> Route(new CardReplacement(Username, Role));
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
        private void RouteToCardDetails(Object sender, RoutedEventArgs e)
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
        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                RechargePlans RouteToRechargePlansWindow = new RechargePlans(Username, Role);

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToRechargePlansWindow.Show();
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

        private void backToDashbaord_Click(object sender, RoutedEventArgs e)
        {
            // Optionally, navigate to another window
            MainWindow adminHome = new MainWindow(Username, Role);
            adminHome.Show();
            this.Close();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string name = NameInput.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show("Please enter a valid name.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Save the name to the file
            File.WriteAllText(secretFilePath, name);

            MessageBox.Show("Name saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

            // Set readonly and disable save button
            NameInput.IsReadOnly = true;
            SaveButton.IsEnabled = false;
        }


        public class ApiResponse
        {
            public string Status { get; set; }
            public string Message { get; set; }
        }



    }
}
