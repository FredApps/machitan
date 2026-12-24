using System;

namespace Machitan.Core;

/// <summary>The address of a local file, as WinUI and the media player take it.</summary>
internal static class LocalFileUri
{
    /// <summary>
    /// Built from the path with '%' and '#' escaped first. A '#' left bare starts a fragment, so
    /// a picture or sound named "a#b.jpg" would be read from "a" and fail without a trace.
    /// </summary>
    internal static Uri Of(string path)
    {
        return new Uri(path.Replace("%", "%25", StringComparison.Ordinal).Replace("#", "%23", StringComparison.Ordinal));
    }
}