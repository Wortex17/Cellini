using System.Text;

namespace Cellini.Core.Desktop.Linux;

/// <summary>
/// An application's <c>.desktop</c> file as far as opening files needs it, see the freedesktop Desktop Entry Specification.
/// </summary>
/// <param name="Name">The application's name, unlocalized</param>
/// <param name="Exec">The command line template with field codes, eg. <c>vlc --started-from-file %U</c></param>
/// <param name="FilePath">Where the entry was read from, for the <c>%k</c> field code; <c>null</c> if unknown</param>
/// <param name="Icon">The icon's name in the icon theme, eg. <c>vlc</c>, or an absolute path; <c>null</c> for none</param>
public sealed record LinuxDesktopEntry(string Name, string Exec, string? FilePath = null, string? Icon = null)
{
    /// <returns>The entry of the <c>[Desktop Entry]</c> group in <paramref name="content"/>, <c>null</c> without <c>Name</c> or <c>Exec</c></returns>
    public static LinuxDesktopEntry? TryParse(string content, string? filePath = null)
    {
        string? name = null;
        string? exec = null;
        string? icon = null;
        var isInMainGroup = false;
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith('['))
            {
                isInMainGroup = line == "[Desktop Entry]";
                continue;
            }
            if (!isInMainGroup)
                continue;
            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
                continue;
            var key = line[..separatorIndex].Trim();
            var value = UnescapeValue(line[(separatorIndex + 1)..].Trim());
            if (key == "Name")
                name = value;
            else if (key == "Exec")
                exec = value;
            else if (key == "Icon")
                icon = value;
        }
        return name is null || exec is null ? null : new LinuxDesktopEntry(name, exec, filePath, string.IsNullOrEmpty(icon) ? null : icon);
    }

    /// <summary>
    /// Expands <see cref="Exec"/> for <paramref name="nativePaths"/>, as file managers do:
    /// <c>%F</c> and <c>%U</c> take all files in one command line, <c>%f</c> and <c>%u</c> one command line per file.
    /// Without a file field code, the application starts once without files.
    /// </summary>
    /// <returns>The command lines to start, each as program and arguments, ie. unquoted</returns>
    public IReadOnlyList<IReadOnlyList<string>> CreateCommandLines(IReadOnlyList<string> nativePaths)
    {
        var arguments = SplitExec(Exec);
        var fieldCode = arguments.Select(GetFileFieldCode).FirstOrDefault(code => code is not null);
        if (fieldCode is 'F' or 'U')
            return [Expand(arguments, nativePaths)];
        if (fieldCode is 'f' or 'u')
            return [.. nativePaths.Select(path => Expand(arguments, [path]))];
        return [Expand(arguments, [])];
    }

    /// <returns>The arguments of an <c>Exec</c> value, quoting resolved, field codes kept</returns>
    public static IReadOnlyList<string> SplitExec(string exec)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        var isQuoted = false;
        var hasArgument = false;
        for (var index = 0; index < exec.Length; index++)
        {
            var character = exec[index];
            if (isQuoted)
            {
                if (character == '\\' && index + 1 < exec.Length)
                    current.Append(exec[++index]);
                else if (character == '"')
                    isQuoted = false;
                else
                    current.Append(character);
            }
            else if (character == '"')
            {
                isQuoted = true;
                hasArgument = true;
            }
            else if (character == ' ')
            {
                if (hasArgument)
                    arguments.Add(current.ToString());
                current.Clear();
                hasArgument = false;
            }
            else
            {
                current.Append(character);
                hasArgument = true;
            }
        }
        if (hasArgument)
            arguments.Add(current.ToString());
        return arguments;
    }

    private static char? GetFileFieldCode(string argument)
    {
        for (var index = 0; index < argument.Length - 1; index++)
        {
            if (argument[index] != '%')
                continue;
            var code = argument[index + 1];
            if (code is 'f' or 'F' or 'u' or 'U')
                return code;
            // Skip the escaped percent sign of "%%"
            index++;
        }
        return null;
    }

    private IReadOnlyList<string> Expand(IReadOnlyList<string> arguments, IReadOnlyList<string> nativePaths)
    {
        var expanded = new List<string>();
        foreach (var argument in arguments)
        {
            // A list code stands alone and becomes one argument per file
            if (argument is "%F" or "%U")
            {
                expanded.AddRange(argument == "%F" ? nativePaths : nativePaths.Select(ToFileUri));
                continue;
            }
            var result = new StringBuilder();
            for (var index = 0; index < argument.Length; index++)
            {
                if (argument[index] != '%' || index + 1 >= argument.Length)
                {
                    result.Append(argument[index]);
                    continue;
                }
                var code = argument[++index];
                switch (code)
                {
                    case '%':
                        result.Append('%');
                        break;
                    case 'f':
                        result.Append(nativePaths.FirstOrDefault());
                        break;
                    case 'u':
                        result.Append(nativePaths.Count > 0 ? ToFileUri(nativePaths[0]) : null);
                        break;
                    case 'c':
                        result.Append(Name);
                        break;
                    case 'k':
                        result.Append(FilePath);
                        break;
                    default:
                        // %i needs an icon, %F and %U within an argument are invalid, others are deprecated; all are dropped
                        break;
                }
            }
            // An argument that consisted of a dropped field code only is left out
            if (result.Length > 0 || argument.Length == 0)
                expanded.Add(result.ToString());
        }
        return expanded;
    }

    /// <returns>The <c>file://</c> URI of an absolute Linux path, every segment percent-encoded, eg. <c>file:///a/my%202.png</c></returns>
    public static string ToFileUri(string nativePath) => "file://" + string.Join('/', nativePath.Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// Resolves the escapes of string values: <c>\s</c>, <c>\n</c>, <c>\t</c>, <c>\r</c> and <c>\\</c>
    /// </summary>
    private static string UnescapeValue(string value)
    {
        if (!value.Contains('\\'))
            return value;
        var result = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '\\' || index + 1 >= value.Length)
            {
                result.Append(value[index]);
                continue;
            }
            var escaped = value[++index];
            result.Append(escaped switch
            {
                's' => ' ',
                'n' => '\n',
                't' => '\t',
                'r' => '\r',
                '\\' => '\\',
                // Unknown escapes are kept, eg. the quoting of Exec values
                _ => $"\\{escaped}",
            });
        }
        return result.ToString();
    }
}
