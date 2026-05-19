using System;
using System.Collections.Generic;
using System.IO;
using System.Management;

namespace arcadeAdminPanel
{
    /// <summary>
    /// Central printer utility — uses WMI (System.Management) only.
    ///
    /// To add the reference in Visual Studio:
    ///   Right-click project → Add Reference → Assemblies → System.Management  (tick it)
    ///
    /// Usage from any window / class:
    ///   List<string>  printers = PrinterManager.GetInstalledPrinters();
    ///   PrinterManager.SavePrinterConfig(name, type, paper);
    ///   PrinterConfig cfg      = PrinterManager.LoadPrinterConfig();
    /// </summary>
    public static class PrinterManager
    {
        // ── Saved config file path ──────────────────────────────────────────────
        private static readonly string ConfigPath =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Arcard", "SecureKey", "printerConfig.txt");

        // ── Paper sizes shown in the Settings dropdown ──────────────────────────
        public static readonly IReadOnlyList<string> ThermalPaperSizes =
            new List<string> { "58mm", "72mm", "80mm", "A4", "A5" }.AsReadOnly();

        // ── Printer type options shown in the Settings dropdown ─────────────────
        public static readonly IReadOnlyList<string> PrinterTypes =
            new List<string> { "thermal", "inkjet", "laser", "dot_matrix" }.AsReadOnly();

        // ════════════════════════════════════════════════════════════════════════
        //  GET INSTALLED PRINTERS  (WMI — no System.Printing reference needed)
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Returns display names of every printer installed on this Windows machine.
        /// Falls back to an empty list if WMI / the spooler is unavailable.
        /// </summary>
        public static List<string> GetInstalledPrinters()
        {
            var list = new List<string>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_Printer"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string name = obj["Name"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(name))
                            list.Add(name);
                    }
                }
            }
            catch
            {
                // WMI unavailable or access denied — return empty, caller handles it
            }
            return list;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  SAVE CONFIG
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Saves the selected printer name, type and paper size to disk.
        /// Format on disk:  printerName|printerType|paperSize
        /// </summary>
        public static void SavePrinterConfig(string printerName, string printerType, string paperSize)
        {
            EnsureDir();
            File.WriteAllText(ConfigPath, $"{printerName}|{printerType}|{paperSize}");
        }

        // ════════════════════════════════════════════════════════════════════════
        //  LOAD CONFIG
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Reads the saved printer config.
        /// Returns <see cref="PrinterConfig.Default"/> when the file does not exist.
        /// </summary>
        public static PrinterConfig LoadPrinterConfig()
        {
            if (!File.Exists(ConfigPath))
                return PrinterConfig.Default;

            try
            {
                string[] parts = File.ReadAllText(ConfigPath).Split('|');
                if (parts.Length == 3)
                    return new PrinterConfig
                    {
                        PrinterName = parts[0],
                        PrinterType = parts[1],
                        PaperSize = parts[2]
                    };
            }
            catch { }

            return PrinterConfig.Default;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  PRIVATE HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private static void EnsureDir()
        {
            string dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  PrinterConfig — simple data class shared across all windows
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Holds the three printer fields.  Read it in Recharge / NewCard like:
    ///   PrinterConfig cfg = PrinterManager.LoadPrinterConfig();
    ///   string name  = cfg.PrinterName;   // e.g. "XP-58 Thermal"
    ///   string type  = cfg.PrinterType;   // e.g. "thermal"
    ///   string paper = cfg.PaperSize;     // e.g. "80mm"
    /// </summary>
    public class PrinterConfig
    {
        public string PrinterName { get; set; } = "";
        public string PrinterType { get; set; } = "thermal";
        public string PaperSize { get; set; } = "80mm";

        public static PrinterConfig Default => new PrinterConfig
        {
            PrinterName = "",
            PrinterType = "thermal",
            PaperSize = "80mm"
        };
    }
}