using Folio.Application.Common.Interfaces;
using Microsoft.Win32;

namespace Folio.Desktop.Services;

/// <summary>
/// WPF implementation of IFilePickerService using native OpenFileDialog.
/// </summary>
public class WpfFilePickerService : IFilePickerService
{
    public Task<string?> PickFolderAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Add a folder of PDFs", Multiselect = false };
        return Task.FromResult(dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FolderName : null);
    }
    public Task<IReadOnlyList<string>> PickPdfFilesAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*",
            Multiselect = true,
            Title = "Add books to Folio"
        };

        if (dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true && dialog.FileNames.Length > 0)
        {
            return Task.FromResult<IReadOnlyList<string>>(dialog.FileNames);
        }

        return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }

    public Task<string?> PickSaveFileAsync(string suggestedFileName, string typeName, string extension)
    {
        var dialog = new SaveFileDialog
        {
            Title = $"Save {typeName.ToLowerInvariant()}",
            FileName = suggestedFileName,
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
            Filter = $"{typeName} (*{extension})|*{extension}",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return Task.FromResult(dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null);
    }

    public Task<string?> PickOpenFileAsync(string typeName, string extension)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Choose a {typeName.ToLowerInvariant()}",
            Filter = $"{typeName} (*{extension})|*{extension}|All files (*.*)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };
        return Task.FromResult(dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null);
    }

}
