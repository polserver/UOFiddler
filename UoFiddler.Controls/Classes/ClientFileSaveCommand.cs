/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// One save, from the format question through to the dialog that says where the files went.
    /// The five tabs whose file type the client ships in either container all go through here.
    /// </summary>
    public sealed class ClientFileSaveCommand
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ILogger<ClientFileSaveCommand> _log;

        // True from the format question until the outcome has been reported.
        private bool _saving;

        // Running background readers per file type. Touched on the UI thread only: readers begin when they are
        // started and end in their completion event, and the save checks it before it starts.
        private readonly Dictionary<FileType, int> _backgroundReads = new Dictionary<FileType, int>();

        /// <param name="client">The client whose files are saved.</param>
        /// <param name="settings">The profile's settings: the output path and the save format option.</param>
        /// <param name="changes">The session's change tracker, whose dirty keys are cleared on success.</param>
        /// <param name="logger">Where failed saves are logged.</param>
        public ClientFileSaveCommand(UltimaClient client, ProfileSettings settings, FileChangeTracker changes,
            ILogger<ClientFileSaveCommand> logger)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(logger);

            _client = client;
            _settings = settings;
            _changes = changes;
            _log = logger;
        }

        /// <summary>
        /// Tells the user a save was refused because a background reader is running. Replaceable so tests do
        /// not show a message box.
        /// </summary>
        internal Action<Control> BusyNotifier { get; set; } = owner => MessageBox.Show(owner?.FindForm(),
            "Wait for the preload to finish before saving.", "Save", MessageBoxButtons.OK, MessageBoxIcon.Information);

        /// <summary>
        /// Registers a reader that reads the store of <paramref name="type"/> on a thread of its own (a
        /// preload). A save of that type is refused until the returned token is disposed. Call and dispose on
        /// the UI thread, e.g. when the worker starts and in its completed event; disposing twice is harmless.
        /// </summary>
        public IDisposable BeginBackgroundRead(FileType type)
        {
            _backgroundReads.TryGetValue(type, out int count);
            _backgroundReads[type] = count + 1;

            return new BackgroundReadToken(this, type);
        }

        /// <summary>
        /// True while a reader registered with <see cref="BeginBackgroundRead"/> for <paramref name="type"/> runs.
        /// </summary>
        public bool IsBackgroundReadRunning(FileType type)
        {
            return _backgroundReads.TryGetValue(type, out int count) && count > 0;
        }

        private void EndBackgroundRead(FileType type)
        {
            if (_backgroundReads.TryGetValue(type, out int count) && count > 0)
            {
                _backgroundReads[type] = count - 1;
            }
        }

        private sealed class BackgroundReadToken : IDisposable
        {
            private ClientFileSaveCommand _owner;
            private readonly FileType _type;

            public BackgroundReadToken(ClientFileSaveCommand owner, FileType type)
            {
                _owner = owner;
                _type = type;
            }

            public void Dispose()
            {
                _owner?.EndBackgroundRead(_type);
                _owner = null;
            }
        }

        /// <summary>
        /// Resolves the container, writes the files on a worker thread and reports the outcome. Returns false
        /// when the user cancelled, the save failed or another save is still running; the dirty flag is then
        /// left alone. Call on the UI thread.
        /// </summary>
        /// <remarks>
        /// The questions and the outcome are asked and shown on the UI thread; only the writing runs on the
        /// worker. Meanwhile every open form but the progress dialog is disabled and does not repaint (see
        /// <see cref="OpenFormsLock"/>), so the UI thread keeps pumping messages without touching the stores
        /// the save reads.
        /// </remarks>
        /// <param name="owner">Control the dialogs belong to.</param>
        /// <param name="type">What is being saved.</param>
        /// <param name="writeMul">
        /// The domain's own save method, called on the worker thread. It is handed a directory to write its
        /// mul and idx into, which is not necessarily the output directory - a uop save writes the mul
        /// somewhere temporary.
        /// </param>
        /// <param name="dirtyKey">A <see cref="FileChangeTracker"/> key to clear on success.</param>
        /// <param name="createProgress">
        /// Optional progress dialog for the slow types. It is created before the save and disposed after,
        /// and its caption carries the pack percentage once the mul has been written. Without one, a dialog
        /// with a marquee bar shows that the save is running.
        /// </param>
        public Task<bool> RunAsync(Control owner, FileType type, Action<string> writeMul, string dirtyKey = null, int mapIndex = 0,
            Func<ProgressBarDialog> createProgress = null)
        {
            ArgumentNullException.ThrowIfNull(writeMul);

            return RunAsync(owner, type, (path, _) => writeMul(path), dirtyKey, mapIndex, createProgress);
        }

        /// <summary>
        /// As <see cref="RunAsync(Control, FileType, Action{string}, string, int, Func{ProgressBarDialog})"/>,
        /// with the save method handed a per-entry progress sink that advances the progress dialog's bar (null
        /// when there is no dialog). The sink may be called on the worker thread as often as it likes.
        /// </summary>
        public async Task<bool> RunAsync(Control owner, FileType type, Action<string, IProgress<int>> writeMul, string dirtyKey = null,
            int mapIndex = 0, Func<ProgressBarDialog> createProgress = null)
        {
            ArgumentNullException.ThrowIfNull(writeMul);

            if (_saving)
            {
                return false;
            }

            // A preload reads the same store on its own thread; the save must not run beside it.
            if (IsBackgroundReadRunning(type))
            {
                BusyNotifier(owner);
                return false;
            }

            _saving = true;

            try
            {
                return await RunCoreAsync(owner, type, writeMul, dirtyKey, mapIndex, createProgress);
            }
            finally
            {
                _saving = false;
            }
        }

        private async Task<bool> RunCoreAsync(Control owner, FileType type, Action<string, IProgress<int>> writeMul, string dirtyKey,
            int mapIndex, Func<ProgressBarDialog> createProgress)
        {
            string outputDirectory = _settings.OutputPath;

            if (!SaveFormatResolver.TryResolve(owner, _client, _settings.SaveFormat, type, outputDirectory, out ContainerFormat format, mapIndex))
            {
                return false;
            }

            if (!ConfirmPreflight(owner, type, format, mapIndex))
            {
                return false;
            }

            string uopName = UopFileNames.For(type, mapIndex).Uop;
            ClientFileSaveResult result;

            try
            {
                using (new WaitCursorScope(owner))
                {
                    result = await SaveInBackgroundAsync(owner, type, writeMul, outputDirectory, format, uopName, mapIndex, createProgress);
                }
            }
            catch (Exception error)
            {
                if (IsGone(owner))
                {
                    _log.LogError(error, "Saving {Type} failed after its window was closed.", type);
                    return false;
                }

                ShowError(owner, type, error);
                return false;
            }

            if (!string.IsNullOrEmpty(dirtyKey))
            {
                _changes.SetChanged(dirtyKey, false);
            }

            if (!IsGone(owner))
            {
                FileSavedDialog.Show(owner?.FindForm(), outputDirectory, BuildMessage(result));
            }

            return true;
        }

        /// <summary>
        /// Runs <see cref="ClientFileSaver.Save"/> on a worker thread with every other form locked, and the
        /// progress dialog live on top of the owner until it returns.
        /// </summary>
        private async Task<ClientFileSaveResult> SaveInBackgroundAsync(Control owner, FileType type, Action<string, IProgress<int>> writeMul,
            string outputDirectory, ContainerFormat format, string uopName, int mapIndex, Func<ProgressBarDialog> createProgress)
        {
            ProgressBarDialog progressDialog = createProgress?.Invoke();
            bool counted = progressDialog != null;

            if (!counted)
            {
                progressDialog = new ProgressBarDialog(0, "Save");
                progressDialog.SetIndeterminate();
            }

            Form ownerForm = owner?.FindForm();

            if (ownerForm != null && !ownerForm.IsDisposed && progressDialog.Owner == null)
            {
                progressDialog.Owner = ownerForm;
            }

            progressDialog.FormClosing += KeepOpen;

            // Says what is being written from the start; a uop save replaces it with the pack percentage once
            // the mul has been written.
            progressDialog.Text = $"Saving {(format == ContainerFormat.Uop ? uopName : UopFileNames.For(type, mapIndex).Mul)}...";

            CoalescedProgress entryProgress = counted ? progressDialog.CreateBackgroundProgress() : null;
            CoalescedProgress packProgress = counted && format == ContainerFormat.Uop
                ? new CoalescedProgress(percent => SetPackCaption(progressDialog, uopName, percent), false, 30)
                : null;

            try
            {
                using (new OpenFormsLock(progressDialog))
                {
                    return await Task.Run(() => ClientFileSaver.Save(_client, type, outputDirectory, format,
                        path => writeMul(path, entryProgress), mapIndex, packProgress));
                }
            }
            finally
            {
                packProgress?.Dispose();
                entryProgress?.Dispose();
                progressDialog.FormClosing -= KeepOpen;
                progressDialog.Dispose();
            }
        }

        /// <summary>
        /// The progress dialog's close box does not stop the save, so it does not close the dialog either.
        /// </summary>
        private static void KeepOpen(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
            }
        }

        private static void SetPackCaption(ProgressBarDialog dialog, string fileName, int percent)
        {
            if (!dialog.IsDisposed)
            {
                dialog.Text = $"Packing {fileName} - {percent}%";
            }
        }

        /// <summary>
        /// True when the owner was closed while the save ran (the session ended), so there is nothing left to
        /// show the outcome on.
        /// </summary>
        private static bool IsGone(Control owner)
        {
            return owner != null && (owner.IsDisposed || owner.FindForm()?.IsDisposed == true);
        }

        /// <summary>
        /// Puts anything the save would quietly cost in front of the user before it runs. Answering no
        /// leaves the output folder untouched.
        /// </summary>
        private bool ConfirmPreflight(Control owner, FileType type, ContainerFormat format, int mapIndex)
        {
            IReadOnlyList<string> concerns;

            try
            {
                concerns = ClientFileSaver.Preflight(_client, type, format, mapIndex);
            }
            catch (Exception error)
            {
                ShowError(owner, type, error);
                return false;
            }

            if (concerns.Count == 0)
            {
                return true;
            }

            var sb = new StringBuilder();

            foreach (string concern in concerns)
            {
                if (sb.Length > 0)
                {
                    sb.AppendLine().AppendLine();
                }

                sb.Append(concern);
            }

            sb.AppendLine().AppendLine().Append("Save anyway?");

            return MessageBox.Show(owner?.FindForm(), sb.ToString(), "Save", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private static string BuildMessage(ClientFileSaveResult result)
        {
            var sb = new StringBuilder();

            sb.Append(result.FilesWritten.Count == 1 ? SaveFeedback.OneFile : SaveFeedback.ManyFiles(result.FilesWritten.Count))
                .AppendLine().Append(string.Join(", ", result.FilesWritten));

            foreach (string warning in result.Warnings)
            {
                sb.AppendLine().AppendLine().Append(warning);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Shows what actually went wrong rather than a bare framework message, and logs the rest.
        /// </summary>
        private void ShowError(Control owner, FileType type, Exception error)
        {
            _log.LogError(error, "Saving {Type} failed.", type);

            var sb = new StringBuilder();

            for (Exception current = error; current != null; current = current.InnerException)
            {
                sb.AppendLine(current.Message);

                if (current.InnerException != null)
                {
                    sb.AppendLine();
                }
            }

            sb.AppendLine();
            sb.AppendLine(error.GetType().FullName);

            string where = error.StackTrace?
                .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?
                .Trim();

            if (!string.IsNullOrEmpty(where))
            {
                sb.AppendLine(where);
            }

            MessageBox.Show(owner?.FindForm(), sb.ToString(), "Save failed", MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}