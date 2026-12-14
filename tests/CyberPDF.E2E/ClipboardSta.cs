using System.Diagnostics.CodeAnalysis;
using System.Windows.Forms;

namespace CyberPDF.E2E;

/// <summary>
/// Clipboard access needs an STA thread; the xUnit test thread is MTA.
/// </summary>
internal static class ClipboardSta
{
    public static string GetText() => Run(Clipboard.GetText);

    public static void SetText(string text) => Run(() =>
    {
        Clipboard.SetText(text);
        return 0;
    });

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "The exception is relayed to the calling test thread instead of crashing the process.")]
    private static T Run<T>(Func<T> action)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException("Clipboard operation timed out.");
        }
        if (failure is not null)
        {
            throw new InvalidOperationException("Clipboard operation failed.", failure);
        }
        return result;
    }
}
