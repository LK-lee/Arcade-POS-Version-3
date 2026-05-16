using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;

namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for Login.xaml
    /// </summary>
    public partial class Login : Window
    {
        public Login()
        {
            InitializeComponent();
            LoadImage();
            GetDomainNameFromFile();
        }

        // Method to handle PasswordBox visibility toggle (no eye icon)
        private void HiddenPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            // You can remove any icon handling here since the eye icon is removed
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

        private string activeRole = string.Empty; // Tracks the active role

        // Event handler for button clicks (Admin or User)
        private void Button_Click(object sender, RoutedEventArgs e)
        {
            // Reset both buttons to default state
            ResetButtonState();

            // Change the background of the clicked button to active state
            Border clickedButton = sender as Border;

            if (clickedButton != null)
            {
                // Set the background to the active color
                LinearGradientBrush activeBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0.4, 0),
                    EndPoint = new Point(0.5, 1)
                };
                activeBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 212, 255), 0));
                activeBrush.GradientStops.Add(new GradientStop(Colors.Black, 1));

                clickedButton.Background = activeBrush;

                // Set active role based on button name
                if (clickedButton.Name == "AdminButton")
                {
                    activeRole = "Admin";
                }
                else if (clickedButton.Name == "UserButton")
                {
                    activeRole = "User";
                }
            }
        }

        // Reset both buttons to their default state
        private void ResetButtonState()
        {
            LinearGradientBrush adminBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0.4, 0),
                EndPoint = new Point(0.5, 1)
            };
            adminBrush.GradientStops.Add(new GradientStop(Color.FromRgb(9, 32, 63), 0));
            adminBrush.GradientStops.Add(new GradientStop(Colors.Black, 1));

            LinearGradientBrush userBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0.4, 0),
                EndPoint = new Point(0.5, 1)
            };
            userBrush.GradientStops.Add(new GradientStop(Colors.Black, 0));
            userBrush.GradientStops.Add(new GradientStop(Color.FromRgb(9, 32, 63), 1));

            AdminButton.Background = adminBrush;
            UserButton.Background = userBrush;

            activeRole = string.Empty; // Reset active role
        }

        // Email textbox focus event handlers
        private void EmailTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            TextBox emailTextBox = sender as TextBox;
            if (emailTextBox.Text == "Username")
            {
                emailTextBox.Text = string.Empty;
                emailTextBox.Foreground = new SolidColorBrush(Colors.Black);
            }
            emailTextBox.BorderBrush = new SolidColorBrush(Colors.LightSkyBlue);
            emailTextBox.BorderThickness = new Thickness(3);
        }

        private void EmailTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            TextBox emailTextBox = sender as TextBox;
            if (string.IsNullOrEmpty(emailTextBox.Text))
            {
                emailTextBox.Text = "Username";
                emailTextBox.Foreground = new SolidColorBrush(Colors.Gray);
            }
            emailTextBox.BorderBrush = new SolidColorBrush(Colors.LightSkyBlue);
            emailTextBox.BorderThickness = new Thickness(2);
        }

        // Password textbox focus event handlers
        private void PasswordTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            TextBox passwordTextBox = sender as TextBox;
            if (passwordTextBox.Text == "Password")
            {
                passwordTextBox.Text = string.Empty;
                passwordTextBox.Foreground = new SolidColorBrush(Colors.Black);
            }
            passwordTextBox.BorderBrush = new SolidColorBrush(Colors.LightSkyBlue);
            passwordTextBox.BorderThickness = new Thickness(3);
        }

        private void PasswordTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            TextBox passwordTextBox = sender as TextBox;
            if (string.IsNullOrEmpty(passwordTextBox.Text))
            {
                passwordTextBox.Text = "Password";
                passwordTextBox.Foreground = new SolidColorBrush(Colors.Gray);
            }
            passwordTextBox.BorderBrush = new SolidColorBrush(Colors.LightSkyBlue);
            passwordTextBox.BorderThickness = new Thickness(2);
        }

        // ApiResponse Class for handling API response
        public class ApiResponse
        {
            public string Status { get; set; }
            public string Message { get; set; }
            public UserData Data { get; set; }   // NOT List<>
        }

        public class UserData
        {
            public int Id { get; set; }
            public string userId { get; set; }
            public string name { get; set; }
            public string role { get; set; }
            public string Name { get; set; }
            public string Username { get; set; }
            public string Password { get; set; }
            public string token { get; set; }
            public string Status { get; set; }
            public string CreatedAt { get; set; }
        }

        // Login event handler
        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            Button loginButton = sender as Button;
            if (loginButton != null)
            {
                loginButton.IsEnabled = false; // Disable the button
            }

            await Task.Delay(2000); // Wait for 2 seconds

            // Validate role selection
            if (string.IsNullOrEmpty(activeRole))
            {
                MessageBox.Show("Please select either Admin or User role.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                loginButton.IsEnabled = true; // Re-enable the button before returning
                return;
            }

            string role = activeRole;
            string emailText = email.Text.Trim();
            string passwordText = HiddenPasswordBox.Password.Trim();

            // Validate Email and Password
            if (string.IsNullOrEmpty(emailText) || !IsValidUsername(emailText))
            {
                MessageBox.Show("Please enter a valid Username.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                loginButton.IsEnabled = true;
                return;
            }
            if (string.IsNullOrEmpty(passwordText))
            {
                MessageBox.Show("Password cannot be empty.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                loginButton.IsEnabled = true;
                return;
            }

            // Prepare login data
            var loginData = new Dictionary<string, string>
    {
        { "role", role },
        { "username", emailText },
        { "password", passwordText },
        { "action", "login" }
    };

            try
            {
                string domainName = GetDomainNameFromFile();
                if (string.IsNullOrEmpty(domainName))
                {
                    MessageBox.Show("Domain name is missing in the secret file.", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    loginButton.IsEnabled = true;
                    return;
                }

                string liveApiUrl = $"https://{domainName}/index.php";

                // Call login API
                var result = await CallLoginApi(liveApiUrl, loginData);

                if (result.Status == "success")
                {
                    // 🔥 SAVE SESSION HERE
                    SessionManager.UserId = int.Parse(result.Data.userId);
                    SessionManager.Token = result.Data.token;
                    SessionManager.Username = result.Data.name;
                    SessionManager.Role = result.Data.role;

                    // Safety check (important)
                    if (string.IsNullOrEmpty(SessionManager.Token))
                    {
                        MessageBox.Show("Login failed: token missing.", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    MessageBox.Show(result.Message, "Success",
                        MessageBoxButton.OK, MessageBoxImage.Information);

                    // Navigate
                    MainWindow mainWindow = new MainWindow(emailText, role);
                    mainWindow.Show();
                    this.Close();
                }
                else
                {
                    MessageBox.Show(result.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                loginButton.IsEnabled = true;
            }
        }


        //private bool IsValidEmail(string email)
        //{
        //    return Regex.IsMatch(email, @"^[\w-]+(\.[\w-]+)*@([\w-]+\.)+[a-zA-Z]{2,7}$");
        //}
        private bool IsValidUsername(string username)
        {
            return Regex.IsMatch(username, @"^(?!.*[_-]{2})[a-zA-Z0-9_-]{3,20}$");
        }

        // Method to call the login API
        private async Task<ApiResponse> CallLoginApi(string url, Dictionary<string, string> parameters)
        {
            using (HttpClient client = new HttpClient())
            {
                var content = new FormUrlEncodedContent(parameters);
                HttpResponseMessage response = await client.PostAsync(url, content);

                if (response.IsSuccessStatusCode)
                {
                    string responseContent = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<ApiResponse>(responseContent);
                }
                else
                {
                    return new ApiResponse { Status = "error", Message = "Login failed" };
                }
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            // Shut down the entire application
            Application.Current.Shutdown();
        }

        private void Home_Route_Trick(Object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                MainWindow Home = new MainWindow("admin@gmail.com", "Admin");

                // Close the current window (optional)
                this.Close();

                // Show the new window
                Home.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
    }
}
