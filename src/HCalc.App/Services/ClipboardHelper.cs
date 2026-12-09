using Windows.ApplicationModel.DataTransfer;

namespace HCalc.App.Services;

/// <summary>
/// Puts text on the clipboard (§10). The clipboard is a convenience, never a reason to
/// crash: another window can hold it.
/// </summary>
internal static class ClipboardHelper
{
    /// <summary>Copies text; empty text is ignored.</summary>
    public static void Copy(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);

        try
        {
            Clipboard.SetContent(package);
        }
        catch (Exception)
        {
            // the clipboard is held by another window; copying is never worth a crash
        }
    }
}
