namespace Cellini.Core.Actions;

/// <summary>
/// Ids of the actions that come with Cellini, see <see cref="NodeAction.Id"/>
/// </summary>
public static class NodeActionIds
{
    /// <summary>
    /// Navigates the browser into a single container, eg. a folder
    /// </summary>
    public const string Enter = "cellini.enter";

    /// <summary>
    /// Opens several containers, each in a new browser, eg. a window
    /// </summary>
    public const string OpenInNewBrowsers = "cellini.open-in-new-browsers";

    /// <summary>
    /// Navigates the browser into the private tree of a Facet of a single node, eg. into a zip file as <c>archive</c>
    /// </summary>
    /// <returns>The id for <paramref name="facet"/>, eg. <c>cellini.browse-as.archive</c></returns>
    public static string BrowseAs(string facet) => $"cellini.browse-as.{facet}";

    /// <summary>
    /// Opens files with their default applications, as the system's file manager does
    /// </summary>
    public const string OpenWithDefaultApplication = "cellini.open-with-default-application";

    /// <summary>
    /// Shows nodes selected in their folder in the system's file manager
    /// </summary>
    public const string Reveal = "cellini.reveal";
}
