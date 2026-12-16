using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Classes
{
    /// <summary>
    /// Asks GitHub for a newer release and offers to open its page.
    /// </summary>
    public sealed class UpdateRunner
    {
        private readonly ILogger<UpdateRunner> _log;

        public UpdateRunner(ILogger<UpdateRunner> logger)
        {
            ArgumentNullException.ThrowIfNull(logger);

            _log = logger;
        }

        /// <param name="uiOwner">
        /// When given, the messages are shown on its UI thread, owned by its form, and dropped (and logged) when it
        /// was closed before the answer came. Without one they are shown on the thread the check ends on.
        /// </param>
        public async Task RunAsync(string repositoryOwner, string repositoryName, Version currentVersion, bool upToDateNotification = true,
            Control uiOwner = null)
        {
            const string updateCheckCaption = "Check for update";

            try
            {
                var updateChecker = new UpdateChecker(repositoryOwner, repositoryName, currentVersion);

                var response = await updateChecker.CheckUpdateAsync().ConfigureAwait(false);
                if (IsGone(uiOwner))
                {
                    _log.LogInformation("Update check answered after its window was closed; nothing shown");
                    return;
                }

                if (response.HasErrors)
                {
                    ShowOnUiThread(uiOwner, owner => MessageBox.Show(owner, $"Update check failed: {response.ErrorMessage}"));
                }
                else if (response.IsNewVersion)
                {
                    string text = $"A new version was found: {response.NewVersion}\r\nDownload now?";
                    DialogResult result = ShowOnUiThread(uiOwner, owner => MessageBox.Show(owner, text, updateCheckCaption, MessageBoxButtons.YesNo));
                    if (result == DialogResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = response.HtmlUrl,
                            UseShellExecute = true
                        });
                    }
                }
                else
                {
                    if (!upToDateNotification)
                    {
                        return;
                    }

                    ShowOnUiThread(uiOwner, owner => MessageBox.Show(owner, "Your version is up-to-date", updateCheckCaption));
                }
            }
            catch (Exception ex)
            {
                // some other exception (connection issues probably). Put in log and continue as usual.
                _log.LogError(ex, "Update check failed");

                if (upToDateNotification && !IsGone(uiOwner))
                {
                    try
                    {
                        ShowOnUiThread(uiOwner, owner => MessageBox.Show(owner, "Update check failed. Check application log for details.", updateCheckCaption));
                    }
                    catch (Exception showError) when (showError is ObjectDisposedException or InvalidOperationException)
                    {
                        // The window closed while the message was on its way.
                        _log.LogInformation("Update check failure message not shown: its window was closed");
                    }
                }
            }
        }

        private static bool IsGone(Control uiOwner)
        {
            return uiOwner != null && (uiOwner.IsDisposed || uiOwner.Disposing || !uiOwner.IsHandleCreated);
        }

        /// <summary>
        /// Runs <paramref name="show"/> on the owner's UI thread with the owner's form (null without an owner).
        /// </summary>
        private static DialogResult ShowOnUiThread(Control uiOwner, Func<IWin32Window, DialogResult> show)
        {
            if (uiOwner == null)
            {
                return show(null);
            }

            if (!uiOwner.InvokeRequired)
            {
                return show(uiOwner.FindForm());
            }

            return (DialogResult)uiOwner.Invoke(new Func<DialogResult>(() => show(uiOwner.FindForm())));
        }
    }
}
