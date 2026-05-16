using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace arcadeAdminPanel
{
    public static class SessionManager
    {
        public static int UserId { get; set; }
        public static string Token { get; set; }
        public static string Username { get; set; }
        public static string Role { get; set; }

        public static bool IsLoggedIn => !string.IsNullOrEmpty(Token);

        public static void Clear()
        {
            UserId = 0;
            Token = null;
            Username = null;
            Role = null;
        }
    }
}
