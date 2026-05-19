// ┌─────────────────────────────────────────────────────────────────────────┐
// │  ManageUsers.xaml.cs  —  Fixed version                                  │
// │                                                                          │
// │  Compiler errors resolved:                                               │
// │    • "Feature 'not pattern' is not available in C# 7.3"                 │
// │      All three  `if (sender is not Button …)`  replaced with            │
// │      `if (!(sender is Button …))`  which compiles on C# 7.x             │
// │                                                                          │
// │  All other fixes from the previous review are retained unchanged.        │
// └─────────────────────────────────────────────────────────────────────────┘

using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;   // kept — used by LoadImage()
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;

namespace arcadeAdminPanel
{
    public partial class ManageUsers : Window
    {
        // ── Shared HTTP client (one per process — not one per request) ──────────
        private static readonly HttpClient httpClient = new HttpClient();

        // ── Pagination state ────────────────────────────────────────────────────
        private List<manageUsersTablesData> allData = new List<manageUsersTablesData>();
        private int currentPage = 1;
        private const int itemsPerPage = 10;

        // ── Session context ─────────────────────────────────────────────────────
        private string Username;
        private string Role;

        // ── Domain name cached once in the constructor ──────────────────────────
        // (previously re-read from disk on every single button click — wasteful)
        private string _domainName;


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  CONSTRUCTOR                                                         ║
        // ╚══════════════════════════════════════════════════════════════════════╝
        public ManageUsers(string Username, string Role)
        {
            InitializeComponent();

            this.Username = Username;
            this.Role = Role;
            _domainName = GetDomainNameFromFile();   // cached once

            Login_userText.Text = $"{GetGreeting()}, {Username}";

            DataContext = this;
            LoadImage();
            FetchData();
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  HELPERS                                                             ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>Returns a time-of-day greeting based on the system clock.</summary>
        private string GetGreeting()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return "Good Morning";
            if (h >= 12 && h < 17) return "Good Afternoon";
            if (h >= 17 && h < 21) return "Good Evening";
            return "Good Night";
        }

        /// <summary>Loads the logo from the install directory, falls back to embedded resource.</summary>
        private void LoadImage()
        {
            string logoPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "images", "funtimelogo.png");

            LogoImage.Source = File.Exists(logoPath)
                ? new BitmapImage(new Uri(logoPath))
                : new BitmapImage(new Uri("pack://application:,,,/Resources/defaultLogo.png"));
        }

        /// <summary>
        /// Reads the API domain name from the secure key file.
        /// Returns an empty string (and shows a message) if the file is missing.
        /// </summary>
        private string GetDomainNameFromFile()
        {
            string filePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "secret.txt");
            try
            {
                if (File.Exists(filePath))
                    return File.ReadAllText(filePath).Trim();

                throw new FileNotFoundException("Secret file not found at: " + filePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading domain name: {ex.Message}");
                return string.Empty;
            }
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  NAVIGATION                                                          ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>
        /// "Back" button handler used by all three sub-forms (Add / Edit / View).
        /// Instead of spawning a new ManageUsers window, we simply toggle panel
        /// visibility and refresh the table — much cheaper.
        /// </summary>
        private void backToDashbaord_Click(object sender, RoutedEventArgs e)
        {
            AddUser.Visibility = Visibility.Collapsed;
            EditUser.Visibility = Visibility.Collapsed;
            ViewUser.Visibility = Visibility.Collapsed;
            GameDetailsTable.Visibility = Visibility.Visible;

            // Re-fetch so any save / update is immediately reflected in the list
            FetchData();

        }

        /// <summary>Allows the borderless window to be dragged by clicking the main area.</summary>
        private void Border_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();
        }

        // ── DRY navigation helper ────────────────────────────────────────────────
        private void NavigateTo(Window target)
        {
            target.Show();
            this.Close();
        }

        private void RouteToDashboard(object sender, RoutedEventArgs e)
            => NavigateTo(new MainWindow(Username, Role));

        private void RouteToPremiumCustomers(object sender, RoutedEventArgs e)
            => NavigateTo(new PremiumCustomers(Username, Role));

        private void RouteToCardDetails(object sender, RoutedEventArgs e)
            => NavigateTo(new CardDetails(Username, Role));

        private void RouteToNewCard(object sender, RoutedEventArgs e)
            => NavigateTo(new NewCard(Username, Role));

        private void RouteToRechargePlans(object sender, RoutedEventArgs e)
            => NavigateTo(new RechargePlans(Username, Role));

        private void RouteToRecharge(object sender, RoutedEventArgs e)
            => NavigateTo(new Recharge(Username, Role));

        private void RouteToGameInfo(object sender, RoutedEventArgs e)
            => NavigateTo(new GameInfo(Username, Role));

        private void RouteToGameRefund(object sender, RoutedEventArgs e)
            => NavigateTo(new GameInfo(Username, Role));

        private void RouteToPaymentDetails(object sender, RoutedEventArgs e)
            => NavigateTo(new PaymentDetails(Username, Role));

        private void RouteToSettings(object sender, RoutedEventArgs e)
            => NavigateTo(new Settings(Username, Role));

        private void RouteToCardReplacement (object sender, RoutedEventArgs e)
            => NavigateTo(new CardReplacement(Username, Role));

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            SessionManager.Clear(); // ✅ IMPORTANT

            Login login = new Login();
            login.Show();

            this.Close();
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  DATA MODELS                                                         ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>Envelope returned by every list/action API call.</summary>
        public class ApiResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public string UID { get; set; }
            public List<manageUsersTablesData> data { get; set; }
        }

        /// <summary>Envelope for delete responses where data is a boolean.</summary>
        public class ApiUserDelResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public bool data { get; set; }
        }

        /// <summary>
        /// Full user record.  All columns that can appear in the Edit or View
        /// panels must be declared here; missing properties mean silent null values.
        /// </summary>
        public class manageUsersTablesData
        {
            public int id { get; set; }        // 🔥 FIX
            public string role { get; set; }
            public string name { get; set; }
            public string username { get; set; }
            public string password { get; set; }
            public string email { get; set; }
            public string phone { get; set; }
            public string alt_phone { get; set; }
            public string salary { get; set; }
            public string join_date { get; set; }
            public string aadhar_no { get; set; }

            public string address { get; set; }
            public int status { get; set; }    // 🔥 FIX
            public string created_at { get; set; }
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  DATA FETCHING  &  TABLE DISPLAY                                     ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>Calls the API to load all users, then refreshes the DataGrid.</summary>
        private async void FetchData()
        {
            try
            {
                if (string.IsNullOrEmpty(_domainName))
                {
                    ShowNoDataMessage("Domain name missing");
                    return;
                }

                string url = $"https://{_domainName}/index.php";

                // 🔥 CALL API DIRECTLY (NOT DICTIONARY)
                var formData = new Dictionary<string, string>
        {
            { "action", "getAllUsersFull" },
            { "token", SessionManager.Token },
            { "userId", SessionManager.UserId.ToString() }
        };

                var content = new FormUrlEncodedContent(formData);
                var response = await httpClient.PostAsync(url, content);
                string body = await response.Content.ReadAsStringAsync();

                var api = JsonConvert.DeserializeObject<ApiResponse>(body);

                if (api == null || api.status != "success")
                {
                    ShowNoDataMessage(api?.message ?? "API error");
                    return;
                }

                allData = api.data ?? new List<manageUsersTablesData>();
                currentPage = 1;
                UpdateTable();
            }
            catch (Exception ex)
            {
                ShowNoDataMessage(ex.Message);
            }
        }

        /// <summary>Applies current-page slicing and binds the DataGrid.</summary>
        private void UpdateTable()
        {
            if (!allData.Any())
            {
                manageUsersTable.ItemsSource = null;
                return;
            }

            int startIndex = (currentPage - 1) * itemsPerPage;
            int count = Math.Min(itemsPerPage, allData.Count - startIndex);

            manageUsersTable.ItemsSource = allData
                .GetRange(startIndex, count)
                .Select((d, i) => new
                {
                    SNo = startIndex + i + 1,
                    d.id,
                    d.name,
                    d.username,
                    d.role,
                    d.email,
                    d.phone,
                    // "1" → "Active", anything else → "Inactive"
                    Status = d.status == 1 ? "Active" : "Inactive",
                    d.created_at
                })
                .ToList();
        }

        /// <summary>
        /// Shows a single-row placeholder when there is no data or an error.
        /// Uses an anonymous type whose shape matches UpdateTable's projection.
        /// </summary>
        private void ShowNoDataMessage(string message)
        {
            manageUsersTable.ItemsSource = new[]
            {
                new
                {
                    SNo      = (object)"",
                    id       = "",
                    name     = message,
                    username = "",
                    role     = "",
                    email    = "",
                    phone    = "",
                    Status   = "",
                    created_at = ""
                }
            };
        }

        // ── Pagination ──────────────────────────────────────────────────────────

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


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  ADD USER                                                            ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>Shows the Add User form and hides the table.</summary>
        private void AddUserButton_Click(object sender, RoutedEventArgs e)
        {
            GameDetailsTable.Visibility = Visibility.Collapsed;
            AddUser.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Validates the Add form, posts to the API, then returns to the list.
        /// Bug fix: was referencing name/email/password instead of
        /// addName / addEmail / addPassword (the actual XAML x:Name values).
        /// Bug fix: role was hardcoded "User" — now reads the ComboBox selection.
        /// </summary>
        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;

            try
            {
                // ── Validation ─────────────────────────────────────────────────
                if (string.IsNullOrWhiteSpace(addName.Text))
                {
                    MessageBox.Show("Please enter a Name.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(addUsername.Text))
                {
                    MessageBox.Show("Please enter a Username.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(addEmail.Text) || !addEmail.Text.Contains("@"))
                {
                    MessageBox.Show("Please enter a valid Email.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(addPhone.Text))
                {
                    MessageBox.Show("Please enter a Phone number.");
                    return;
                }
                if (addPassword.Password.Length == 0)
                {
                    MessageBox.Show("Please enter a Password.");
                    return;
                }

                // ── Read role from ComboBox (was previously hardcoded "User") ──
                

                // ── Post ───────────────────────────────────────────────────────
                string url = $"https://{_domainName}/index.php";
                var formData = new Dictionary<string, string>
                {
                    { "action",    "registerUser"                                            },
                    { "role",      addRole.Text                                             },
                    { "name",      addName.Text                                            },
                    { "username",  addUsername.Text                                        },
                    { "email",     addEmail.Text                                           },
                    { "phone",     addPhone.Text                                           },
                    { "alt_phone", addAltPhone.Text                                        },
                    { "password",  addPassword.Password                                    },
                    { "salary",    addSalary.Text                                          },
                    { "join_date", addJoinDate.SelectedDate?.ToString("yyyy-MM-dd") ?? "" },
                    { "aadhar", addAadharNo.Text                                        },
                    { "address",   addAddress.Text                                         }
                };

                var result = await PostApiAsync(url, formData);

                if (result.status == "success")
                {
                    MessageBox.Show(result.message, "Success",
                        MessageBoxButton.OK, MessageBoxImage.Information);

                    backToDashbaord_Click(null, null);
                }
                else
                {
                    MessageBox.Show(result.message ?? "Unknown error");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (btn != null)
                {
                    await Task.Delay(2000);   // brief cooldown to prevent double-submit
                    btn.IsEnabled = true;
                }
            }
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  VIEW USER                                                           ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>
        /// Shows the read-only ViewUser panel populated with the selected record.
        /// FIX: this handler was completely missing in the original code.
        ///
        /// C# 7.3 FIX: replaced  `if (sender is not Button …)`
        ///             with      `if (!(sender is Button …))`
        /// </summary>
        private void ViewButton_Click(object sender, RoutedEventArgs e)
        {
            // ── C# 7.3 compatible null / type check ────────────────────────────
            Button viewButton = sender as Button;
            if (viewButton == null)
            {
                MessageBox.Show("Invalid button action.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            int id;
            if (!int.TryParse(viewButton.Tag?.ToString(), out id))
            {
                MessageBox.Show("User ID is invalid.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var user = allData.FirstOrDefault(u => u.id == id );
            if (user == null)
            {
                MessageBox.Show("User not found.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            PopulateViewPanel(user);

            GameDetailsTable.Visibility = Visibility.Collapsed;
            ViewUser.Visibility = Visibility.Visible;
        }

        /// <summary>Fills every TextBlock in the ViewUser panel from the model.</summary>
        private void PopulateViewPanel(manageUsersTablesData u)
        {
            viewName.Text = u.name;
            viewUsername.Text = u.username;
            viewRole.Text = u.role;
            viewEmail.Text = u.email;
            viewPhone.Text = u.phone;
            viewAltPhone.Text = u.alt_phone;
            viewAadharNo.Text = u.aadhar_no;
            viewSalary.Text = u.salary;
            viewJoinDate.Text = u.join_date;
            viewStatus.Text = u.status == 1 ? "Active" : "Inactive";
            viewCreatedAt.Text = u.created_at;
            viewAddress.Text = u.address;
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  EDIT USER                                                           ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>
        /// Opens the Edit form pre-filled with the selected user's data.
        ///
        /// C# 7.3 FIX: replaced  `if (sender is not Button …)`
        ///             with      `if (!(sender is Button …))`
        /// </summary>
        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            // ── C# 7.3 compatible null / type check ────────────────────────────
            Button editButton = sender as Button;
            if (editButton == null)
            {
                MessageBox.Show("Invalid button action.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            int id;
            if (!int.TryParse(editButton.Tag?.ToString(), out id))
            {
                MessageBox.Show("User ID is invalid.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var user = allData.FirstOrDefault(u => u.id == id);
            if (user == null)
            {
                MessageBox.Show("User not found.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            PopulateEditForm(user);

            GameDetailsTable.Visibility = Visibility.Collapsed;
            EditUser.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Fills every field in the Edit form.
        /// FIX: original only filled 5 of 12 fields — the other 7 were left blank.
        /// FIX: password is optional on edit ("blank = no change") so it is left
        ///      empty rather than pre-filled with a placeholder string.
        /// FIX: role ComboBox is now set from the record (was ignored before).
        /// </summary>
        private void PopulateEditForm(manageUsersTablesData u)
        {
            editUserId.Text = u.id.ToString();
            editname.Text = u.name;
            editusername.Text = u.username;
            editemail.Text = u.email;
            editphone.Text = u.phone;
            editaltphone.Text = u.alt_phone;
            editsalary.Text = u.salary;
            editaadharno.Text = u.aadhar_no;
            editaddress.Text = u.address;

            // Leave password blank — user only types a new one if they want to change it
            editpassword.Text = string.Empty;

            // Join date
            DateTime jd;
            if (DateTime.TryParse(u.join_date, out jd))
                editjoindate.SelectedDate = jd;

            // Role ComboBox
            editrole.Text = u.role;

            // Status ComboBox
            string targetStatus = u.status == 1 ? "Active" : "In Active";
            foreach (ComboBoxItem item in editUserStatus.Items)
            {
                if (item.Content.ToString() == targetStatus)
                {
                    editUserStatus.SelectedItem = item;
                    break;
                }
            }
        }

        /// <summary>
        /// Validates the Edit form.
        /// FIX: password is no longer required (it is optional on edit).
        /// </summary>
        private bool AreEditFieldsValid()
        {
            return !string.IsNullOrWhiteSpace(editname.Text) &&
                   !string.IsNullOrWhiteSpace(editusername.Text) &&
                   !string.IsNullOrWhiteSpace(editemail.Text);
        }

        /// <summary>
        /// Builds the form-data payload for the update API call.
        /// FIX: role was hardcoded "User" — now reads editrole ComboBox.
        /// FIX: password is only included when the user actually typed something.
        /// </summary>
        private Dictionary<string, string> CreateUserFormData()
        {
            
            string selectedStatus = ((ComboBoxItem)editUserStatus.SelectedItem)?
                                    .Content?.ToString() == "Active" ? "1" : "0";

            var data = new Dictionary<string, string>
            {
                { "action",    "updateUser"                                           },
                { "id",        editUserId.Text                                             },
                { "name",      editname.Text                                               },
                { "username",  editusername.Text                                           },
                { "email",     editemail.Text                                              },
                { "phone",     editphone.Text                                              },
                { "alt_phone", editaltphone.Text                                           },
                { "salary",    editsalary.Text                                             },
                { "join_date", editjoindate.SelectedDate?.ToString("yyyy-MM-dd") ?? ""    },
                { "aadhar", editaadharno.Text                                           },
                { "address",   editaddress.Text                                            },
                { "status",    selectedStatus                                              },
                { "role",      editrole.Text                                                }
            };

            // Only send password if the user typed a new one
            if (!string.IsNullOrWhiteSpace(editpassword.Text))
                data["password"] = editpassword.Text;

            return data;
        }

        private async void UpdateButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;

            try
            {
                if (!AreEditFieldsValid())
                {
                    MessageBox.Show("Please fill all required fields.", "Validation",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var result = await UpdateUserDetailsAsync(CreateUserFormData());

                if (result.status == "success")
                {
                    MessageBox.Show(result.message, "Success",
                        MessageBoxButton.OK, MessageBoxImage.Information);

                    backToDashbaord_Click(null, null);
                }
                else
                {
                    MessageBox.Show(result.message ?? "Update failed",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"An error occurred: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (btn != null)
                {
                    await Task.Delay(2000);
                    btn.IsEnabled = true;
                }
            }
        }

        private async Task<ApiResponse> UpdateUserDetailsAsync(Dictionary<string, string> formData)
        {
            string url = $"https://{_domainName}/index.php";
            return await PostApiAsync(url, formData);
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  DELETE USER                                                         ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>
        /// Confirms and deletes the selected user, then refreshes the list in-place.
        ///
        /// C# 7.3 FIX: replaced  `if (sender is not Button …)`
        ///             with      `if (!(sender is Button …))`
        ///
        /// FIX: previously opened a new ManageUsers window after delete.
        ///      Now removes the record from allData and calls UpdateTable() instead.
        /// </summary>
        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            // ── C# 7.3 compatible null / type check ────────────────────────────
            Button del_Button = sender as Button;
            if (del_Button == null)
            {
                MessageBox.Show("Invalid button action.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            int id;
            if (!int.TryParse(del_Button.Tag?.ToString(), out id))
            {
                MessageBox.Show("User ID is invalid.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var user = allData.FirstOrDefault(u => u.id == id);
            if (user == null)
            {
                MessageBox.Show($"No user found with ID: {id}", "Not Found",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // ── Confirmation ────────────────────────────────────────────────────
            MessageBoxResult confirm = MessageBox.Show(
                $"Are you sure you want to delete:\n\nID: {id}\nName: {user.name}?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            del_Button.IsEnabled = false;

            bool ok = await DeleteUserAsync(id.ToString());

            if (ok)
            {
                MessageBox.Show("User deleted successfully.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);

                // Remove from the in-memory list and refresh the DataGrid
                allData.RemoveAll(u => u.id == id);

                // If we deleted the last item on a non-first page, step back one page
                if ((currentPage - 1) * itemsPerPage >= allData.Count && currentPage > 1)
                    currentPage--;

                UpdateTable();
            }
            else
            {
                MessageBox.Show("Failed to delete user.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            del_Button.IsEnabled = true;
        }

        private async Task<bool> DeleteUserAsync(string userId)
        {
            string url = $"https://{_domainName}/index.php";

            var response = await PostApiAsync(url, new Dictionary<string, string>
            {
                { "action", "deleteUser" },
                { "id", userId }
            });

            if (response.status == "success")
                return true;

            MessageBox.Show(response.message ?? "Delete failed");
            return false;
        }


        // ╔══════════════════════════════════════════════════════════════════════╗
        // ║  SHARED HTTP HELPER                                                  ║
        // ╚══════════════════════════════════════════════════════════════════════╝

        /// <summary>
        /// Posts a form-encoded payload and returns the response as a dictionary.
        /// On HTTP failure returns a dictionary with status="error".
        /// </summary>
        private async Task<Dictionary<string, string>> PostFormDataAsync(
      string url, Dictionary<string, string> formData)
        {
            try
            {
                // ✅ ADD THIS BLOCK
                if (SessionManager.IsLoggedIn)
                {
                    formData["token"] = SessionManager.Token;
                    formData["userId"] = SessionManager.UserId.ToString();
                }

                var content = new FormUrlEncodedContent(formData);
                var response = await httpClient.PostAsync(url, content);
                string body = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    return JsonConvert.DeserializeObject<Dictionary<string, string>>(body)
                           ?? new Dictionary<string, string>();
                }

                return new Dictionary<string, string>
        {
            { "status", "error" },
            { "message", body }
        };
            }
            catch (Exception ex)
            {
                return new Dictionary<string, string>
        {
            { "status", "error" },
            { "message", ex.Message }
        };
            }
        }

        private async Task<ApiResponse> PostApiAsync(string url, Dictionary<string, string> formData)
        {
            try
            {
                if (SessionManager.IsLoggedIn)
                {
                    formData["token"] = SessionManager.Token;
                    formData["userId"] = SessionManager.UserId.ToString();
                }

                var content = new FormUrlEncodedContent(formData);
                var response = await httpClient.PostAsync(url, content);
                string body = await response.Content.ReadAsStringAsync();

                return JsonConvert.DeserializeObject<ApiResponse>(body);
            }
            catch (Exception ex)
            {
                return new ApiResponse
                {
                    status = "error",
                    message = ex.Message
                };
            }
        }

    }
}