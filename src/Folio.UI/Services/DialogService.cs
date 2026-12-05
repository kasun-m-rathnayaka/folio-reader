using System.Collections;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;

namespace Folio.UI.Services;

/// <summary>Opens modal dialogs rendered by <c>DialogHost</c> as native &lt;dialog&gt; elements.</summary>
public sealed class DialogService
{
    private readonly List<DialogReference> _open = [];

    internal event Action? Changed;
    internal IReadOnlyList<DialogReference> Open => _open;

    public Task<DialogReference> ShowAsync<TDialog>(string title, DialogOptions options) where TDialog : IComponent =>
        ShowAsync<TDialog>(title, null, options);

    public Task<DialogReference> ShowAsync<TDialog>(string title, DialogParameters<TDialog>? parameters = null, DialogOptions? options = null)
        where TDialog : IComponent
    {
        var dialog = new DialogReference(this, typeof(TDialog), title, parameters?.ToDictionary() ?? [], options ?? new DialogOptions());
        _open.Add(dialog);
        Changed?.Invoke();
        return Task.FromResult(dialog);
    }

    internal void Remove(DialogReference dialog)
    {
        if (_open.Remove(dialog)) Changed?.Invoke();
    }
}

public enum MaxWidth { Small, Medium, Large }

public sealed class DialogOptions
{
    public bool FullWidth { get; init; } = true;
    public MaxWidth MaxWidth { get; init; } = MaxWidth.Small;
}

public sealed record DialogResult(bool Canceled, object? Data)
{
    public static DialogResult Ok(object? data) => new(false, data);
    public static DialogResult Cancel() => new(true, null);
}

/// <summary>An open dialog. Dialog components receive it as a cascading parameter to close themselves.</summary>
public sealed class DialogReference
{
    private readonly DialogService _owner;
    private readonly TaskCompletionSource<DialogResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal DialogReference(DialogService owner, Type componentType, string title, IDictionary<string, object?> parameters, DialogOptions options)
    {
        _owner = owner; ComponentType = componentType; Title = title; Parameters = parameters; Options = options;
    }

    public Type ComponentType { get; }
    public string Title { get; }
    public IDictionary<string, object?> Parameters { get; }
    public DialogOptions Options { get; }
    public Task<DialogResult> Result => _result.Task;

    public void Close(DialogResult result)
    {
        if (_result.TrySetResult(result)) _owner.Remove(this);
    }

    public void Close(object? data) => Close(DialogResult.Ok(data));
    public void Cancel() => Close(DialogResult.Cancel());
}

/// <summary>Typed dialog parameters: <c>new DialogParameters&lt;EditBookDialog&gt; { { x =&gt; x.Book, book } }</c>.</summary>
public sealed class DialogParameters<TDialog> : IEnumerable<KeyValuePair<string, object?>>
{
    private readonly Dictionary<string, object?> _values = [];

    public void Add<TValue>(Expression<Func<TDialog, TValue>> property, TValue value)
    {
        if (property.Body is not MemberExpression member) throw new ArgumentException("Use a property of the dialog, e.g. x => x.Title.", nameof(property));
        _values[member.Member.Name] = value;
    }

    internal Dictionary<string, object?> ToDictionary() => new(_values);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => _values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
