using System;
using System.Windows;
using System.Windows.Media.Imaging;
using System.IO;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;
using System.Data;


namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for SuperAdmin.xaml
    /// </summary>
    public partial class SuperAdmin : Window
    {
        public SuperAdmin()
        {
            InitializeComponent();
            
            
        }


        private void RouteToSubscription(object sender, RoutedEventArgs e)
        {
            try
            {
                // Create an instance of the NewCard window
                Subscription RouteToSubscriptionWindow = new Subscription();

                // Close the current window (optional)
                this.Close();

                // Show the new window
                RouteToSubscriptionWindow.Show();
            }
            catch (Exception ex)
            {
                // Show any exceptions in a MessageBox
                MessageBox.Show(ex.Message);
            }
        }
        // ApiResponse Class (Updated to match API response structure)
        public class ApiResponse
        {
            public string success { get; set; } // Matches the "success" field in the response
            public string message { get; set; }
            public List<UserData> LoginData { get; set; } // Matches "LoginData" in the response
        }

        public class UserData
        {
            public string id { get; set; }
            public string name { get; set; }
            public string email { get; set; }
        }

        // Login_Click Event Handler
        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            // Validate Email
            string emailText = email.Text.Trim();
            if (string.IsNullOrEmpty(emailText) || !IsValidEmail(emailText))
            {
                MessageBox.Show("Please enter a valid email address.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string passwordText = password.Password.Trim();
            if (string.IsNullOrEmpty(passwordText))
            {
                MessageBox.Show("Password cannot be empty.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Prepare Login Data
            var loginData = new Dictionary<string, string>
            {
                { "email", emailText },
                { "password", passwordText },
                { "action", "login" }
            };

            // API URL
            string apiUrl = "https://apis.funtimeindia.in/getapi.php";

            // Call the API
            var result = await CallLoginApi(apiUrl, loginData);

            if (result != null && result.success == "Login Successfully!")
            {
                MessageBox.Show(result.success, "Super Admin NNL Success", MessageBoxButton.OK, MessageBoxImage.Information);

                // Navigate to MainWindow
                VerifyKey LoginWindow = new VerifyKey();
                LoginWindow.Show();
                this.Close();
            }
            else
            {
                MessageBox.Show(result?.message ?? "An error occurred.", "Login Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // CallLoginApi Method
        private async Task<ApiResponse> CallLoginApi(string apiUrl, Dictionary<string, string> loginData)
        {
            using (HttpClient client = new HttpClient())
            {
                try
                {
                    var content = new FormUrlEncodedContent(loginData);
                    HttpResponseMessage response = await client.PostAsync(apiUrl, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string responseContent = await response.Content.ReadAsStringAsync();
                        return JsonConvert.DeserializeObject<ApiResponse>(responseContent);
                    }
                    else
                    {
                        return new ApiResponse { success = "error", message = "Failed to contact the server." };
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return null;
                }
            }
        }

        // IsValidEmail Method
        public static bool IsValidEmail(string email)
        {
            var emailPattern = @"^[^@]+@[^@]+\.[^@]+$";
            return Regex.IsMatch(email, emailPattern);
        }

        // GotFocus and LostFocus Handlers for Email and Password (if not already defined in XAML)
        private void EmailTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            TextBox emailTextBox = sender as TextBox;
            if (emailTextBox.Text == "Email")
            {
                emailTextBox.Text = string.Empty;
                emailTextBox.Foreground = new SolidColorBrush(Colors.Black);
            }
        }

        private void EmailTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            TextBox emailTextBox = sender as TextBox;
            if (string.IsNullOrEmpty(emailTextBox.Text))
            {
                emailTextBox.Text = "Email";
                emailTextBox.Foreground = new SolidColorBrush(Colors.Gray);
            }
        }

        private void PasswordBox_GotFocus(object sender, RoutedEventArgs e)
        {
            PasswordBox passwordBox = sender as PasswordBox;
            if (passwordBox.Password == "Password")
            {
                passwordBox.Password = string.Empty;
                passwordBox.Foreground = new SolidColorBrush(Colors.Black);
            }
        }

        private void PasswordBox_LostFocus(object sender, RoutedEventArgs e)
        {
            PasswordBox passwordBox = sender as PasswordBox;
            if (string.IsNullOrEmpty(passwordBox.Password))
            {
                passwordBox.Password = "Password";
                passwordBox.Foreground = new SolidColorBrush(Colors.Gray);
            }
        }


    }
}
