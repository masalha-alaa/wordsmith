#if STORE
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Windows.Services.Store;
using Windows.System;

namespace Wordsmith
{
    internal static class StoreUpdates
    {
        private static readonly Uri StoreProductPage = new Uri("ms-windows-store://pdp/?ProductId=9NT8B4PZNN0X");
        private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(20);

        [ComImport, Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IInitializeWithWindow
        {
            void Initialize(IntPtr hwnd);
        }

        internal static async Task<bool?> CheckAsync(Window owner)
        {
            try {
                var context = StoreContext.GetDefault();
                // WPF has no CoreWindow. Give the Store the About window's handle for any UI it needs to show.
                ((IInitializeWithWindow)(object)context).Initialize(new WindowInteropHelper(owner).Handle);
                using (var timeout = new CancellationTokenSource(CheckTimeout)) {
                    var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync().AsTask(timeout.Token);
                    return updates.Count > 0;
                }
            } catch (Exception error) {
                if (!IsStoreError(error)) throw;
                return null;
            }
        }

        internal static async Task<bool> OpenAsync()
        {
            try {
                return await Launcher.LaunchUriAsync(StoreProductPage);
            } catch (Exception error) {
                if (!IsStoreError(error)) throw;
                return false;
            }
        }

        private static bool IsStoreError(Exception error)
        {
            // .NET Framework can project WinRT failures with unmapped HRESULTs as plain exceptions.
            return error is ExternalException || error is InvalidOperationException || error is UnauthorizedAccessException ||
                error is IOException || error is OperationCanceledException || error.GetType() == typeof(Exception);
        }
    }
}
#endif
