using Microsoft.Win32;

namespace DeskNotes
{
    internal static class StartupManager
    {
        private const string ValueName = "DeskNotes";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsEnabled(string executablePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (key == null) return false;
                object value = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null) return false;
                string expected = "\"" + executablePath + "\" --minimized";
                return string.Equals(value.ToString(), expected, System.StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void SetEnabled(bool enabled, string executablePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled)
                    key.SetValue(ValueName, "\"" + executablePath + "\" --minimized", RegistryValueKind.String);
                else
                    key.DeleteValue(ValueName, false);
            }
        }
    }
}
