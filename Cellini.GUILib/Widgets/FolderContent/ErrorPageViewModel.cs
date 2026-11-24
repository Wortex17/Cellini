using Cellini.Core.Browsing;
using Cellini.Core.Nodes;
using Cellini.Core.Paths;
using CommunityToolkit.Mvvm.Input;

namespace Cellini.GUILib.Widgets.FolderContent;

/// <summary>
/// A page shown in place of the folder content when the location cannot be shown, like a web browser's 404 or 403 page.
/// </summary>
/// <remarks>Errors never open dialogs or move the browser elsewhere; the user decides what to do from the page.</remarks>
public sealed class ErrorPageViewModel
{
    /// <returns>An HTTP-like status code, eg. <c>404</c>. Empty for pages that are not errors.</returns>
    public string StatusCode { get; }

    public string Title { get; }

    public string Description { get; }

    /// <returns>Technical detail, eg. the message of the underlying error. May be empty.</returns>
    public string Detail { get; }

    public string Address { get; }

    public bool HasDetail => Detail.Length > 0;

    public IAsyncRelayCommand RetryCommand { get; }

    public IAsyncRelayCommand GoUpCommand { get; }

    public static ErrorPageViewModel ForError(NodeError error, NodePath? path, IFacetBrowser browser)
    {
        var (statusCode, title, description) = error.Kind switch
        {
            NodeErrorKind.NotFound => ("404", "Not found", "There is nothing at this address. It may have been moved, renamed or deleted."),
            NodeErrorKind.AccessDenied => ("403", "Access denied", "You do not have permission to view the contents of this location."),
            NodeErrorKind.InvalidPath => ("400", "Invalid address", "This address cannot be browsed."),
            NodeErrorKind.Unavailable => ("503", "Unavailable", "This location is not available right now, eg. a drive without medium."),
            _ => ("500", "Something went wrong", "This location could not be opened."),
        };
        return new ErrorPageViewModel(statusCode, title, description, error.Message, path, browser);
    }

    public static ErrorPageViewModel ForFile(NodePath path, IFacetBrowser browser)
    {
        return new ErrorPageViewModel("", "This is a file", "Showing the contents of files is not supported yet.", "", path, browser);
    }

    private ErrorPageViewModel(string statusCode, string title, string description, string detail, NodePath? path, IFacetBrowser browser)
    {
        StatusCode = statusCode;
        Title = title;
        Description = description;
        Detail = detail;
        Address = path?.ToString() ?? "";
        const AsyncRelayCommandOptions options = AsyncRelayCommandOptions.AllowConcurrentExecutions;
        RetryCommand = new AsyncRelayCommand(browser.RefreshAsync, options);
        GoUpCommand = new AsyncRelayCommand(browser.GoUpAsync, () => browser.CanGoUp, options);
    }
}
