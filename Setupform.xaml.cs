using System;
using System.Linq;
using System.Windows;
using System.IO; // For file handling (e.g., System.IO.Path)
using System.Net; // For networking functionality
using System.Net.Sockets; // For socket programming

namespace arcadeAdminPanel
{
    /// <summary>
    /// Interaction logic for Setupform.xaml
    /// </summary>
    public partial class Setupform : Window
    {
      
     private readonly string secretFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey", "secret.txt");

        public Setupform()
        {
            InitializeComponent();
            InitializeApp();
            Loaded += MainWindow_Loaded; // Subscribe to the Loaded event
        }

        private void InitializeApp()
        {
            string directoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arcard", "SecureKey");

            // Ensure the directory exists
            if (!Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath); // Create the directory if it doesn't exist
            }

            // Define the file path where the key will be saved
            string secretFilePath = Path.Combine(directoryPath, "secret.txt");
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
                                                                                                                                                                                                                                                                                                                                
        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                string ipv4Address = GetLocalIPv4();
                IpAddressTextBox.Text = ipv4Address;
            }
            catch (Exception ex)
            {
                IpAddressTextBox.Text = "Error: Unable to fetch IPv4 address.";
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetLocalIPv4()
        {
            var host = Dns.GetHostEntry(Dns.GetHostName());
            return host.AddressList
                       .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork)?
                       .ToString() ?? "IPv4 Address not found";
        }

        private void backToDashbaord_Click(object sender, RoutedEventArgs e)
        {
            // Shut down the entire application
            Application.Current.Shutdown();
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(IpAddressTextBox.Text);
            // Show a message box as an alert after the text is copied
            MessageBox.Show("Text copied to clipboard!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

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


    }
}
