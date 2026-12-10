#if STORE
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.System;

namespace Wordsmith
{
    internal static class StoreUpdates
    {
        private static readonly Uri StoreProductPage = new Uri("ms-windows-store://pdp/?ProductId=9NT8B4PZNN0X");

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
