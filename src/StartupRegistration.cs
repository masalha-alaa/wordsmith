using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading.Tasks;
#if STORE
using Windows.ApplicationModel;
#else
using System.Reflection;
using Microsoft.Win32;
#endif

namespace Wordsmith
{
    internal static class StartupRegistration
    {
#if STORE
        // Matches the startup task declared in the Store package manifest.
        private const string TaskId = "WordsmithStartup";

        internal static async Task<bool> ReadAsync()
        {
            var task = await StartupTask.GetAsync(TaskId);
            return IsEnabled(task.State);
        }

        internal static async Task<bool> SetAsync(bool enabled)
        {
            var task = await StartupTask.GetAsync(TaskId);
            var state = task.State;
            if (enabled && state == StartupTaskState.Disabled)
                state = await task.RequestEnableAsync();
            else if (!enabled && state == StartupTaskState.Enabled) {
                task.Disable();
                state = task.State;
            }
            return IsEnabled(state);
        }

        private static bool IsEnabled(StartupTaskState state)
        {
            return state == StartupTaskState.Enabled || state == StartupTaskState.EnabledByPolicy;
        }
#else
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static Task<bool> ReadAsync()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return Task.FromResult(key != null && key.GetValue(AppInfo.Name) is string);
        }

        internal static Task<bool> SetAsync(bool enabled)
        {
            if (enabled) {
                string command = "\"" + Assembly.GetEntryAssembly().Location + "\"";
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                    key.SetValue(AppInfo.Name, command, RegistryValueKind.String);
            } else {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(AppInfo.Name, false);
            }
            return Task.FromResult(enabled);
        }
#endif

        internal static bool IsAccessError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
                error is COMException || error is InvalidOperationException;
        }
    }
}
