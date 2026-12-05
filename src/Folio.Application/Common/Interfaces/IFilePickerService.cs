namespace Folio.Application.Common.Interfaces;

/// <summary>
/// Port for opening native desktop file pickers without coupling domain/UI to platform assemblies.
/// </summary>
public interface IFilePickerService
{
    Task<IReadOnlyList<string>> PickPdfFilesAsync();
    Task<string?> PickFolderAsync() => Task.FromResult<string?>(null);
    /// <summary>Asks where to save a file of the given type; null when cancelled.</summary>
    Task<string?> PickSaveFileAsync(string suggestedFileName, string typeName, string extension) => Task.FromResult<string?>(null);
    /// <summary>Asks for one existing file of the given type; null when cancelled.</summary>
    Task<string?> PickOpenFileAsync(string typeName, string extension) => Task.FromResult<string?>(null);
}

