using System;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.IO;

namespace arcadeAdminPanel
{
   
    public partial class Subscription : Window
    {
        public Subscription()
        {
            InitializeComponent();
            Loaded += Key_expair_Loaded;
            LoadImage();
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

        private void Key_expair_Loaded(object sender, RoutedEventArgs e)
        {
            // Start the fade-in and fade-out animation
            Storyboard storyboard = (Storyboard)FindResource("FadeInOutStoryboard");
            storyboard.Begin();
        }



        private void Button_Click(object sender, RoutedEventArgs e)
        {
            // Navigate to login screen or close this window
            SuperAdmin LoginWindow = new SuperAdmin();
            LoginWindow.Show();
            this.Close();
        }




    }
}
