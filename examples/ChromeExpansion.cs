using System;

namespace DesktopTurntable.Examples
{
    /// <summary>
    /// Chrome expansion plugin: hover a Chrome window in the wheel space to get its open tabs
    /// and a 收藏夹 folder (bookmark tree, any depth, paged).
    /// Build: csc /target:library /codepage:65001 /out:dist\ChromeExpansion.dll
    ///            /reference:dist\DesktopTurntable.exe /reference:System.Web.Extensions.dll
    ///            examples\ChromeExpansion.cs examples\BrowserExpansionCommon.cs
    /// Install: copy dist\ChromeExpansion.dll to %LOCALAPPDATA%\DesktopTurntable\expansions.
    /// Remove the DLL to disable Chrome support without touching Edge.
    /// </summary>
    public sealed class ChromeExpansion : BrowserExpansionBase
    {
        public override string Id { get { return "chrome-tabs-bookmarks"; } }

        public override string DisplayName { get { return "Chrome · 标签页与收藏夹"; } }

        protected override string ProcessName { get { return "chrome.exe"; } }

        protected override string UserDataSubDir { get { return @"Google\Chrome\User Data"; } }
    }
}
