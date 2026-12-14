using System.Runtime.InteropServices;

namespace Machitan.Interop;

/// <summary>
/// shell32.dll imports. Only what is used is declared.
/// SHGetFileInfo is deliberately absent: it can overflow the stack on .NET 9/10.
/// </summary>
internal static partial class Shell32
{
    internal const uint ABM_NEW = 0;
    internal const uint ABM_REMOVE = 1;
    internal const uint ABM_QUERYPOS = 2;
    internal const uint ABM_SETPOS = 3;
    internal const uint ABM_GETSTATE = 4;
    internal const uint ABM_GETTASKBARPOS = 5;
    internal const uint ABM_ACTIVATE = 6;
    internal const uint ABM_GETAUTOHIDEBAH = 7;
    internal const uint ABM_SETAUTOHIDEBAH = 8;
    internal const uint ABM_WINDOWPOSCHANGED = 9;
    internal const uint ABM_SETSTATE = 10;
    internal const uint ABM_GETAUTOHIDEBAR = 11;
    internal const uint ABM_SETAUTOHIDEBAR = 12;

    internal const uint ABS_AUTOHIDE = 1;

    internal const uint ABE_LEFT = 0;
    internal const uint ABE_TOP = 1;
    internal const uint ABE_RIGHT = 2;
    internal const uint ABE_BOTTOM = 3;

    internal const uint ABN_POSCHANGED = 1;
    internal const uint ABN_FULLSCREENAPP = 2;

    [LibraryImport("shell32.dll")]
    internal static partial nuint SHAppBarMessage(uint message, ref APPBARDATA data);
}
