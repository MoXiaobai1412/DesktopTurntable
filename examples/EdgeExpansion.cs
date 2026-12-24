using System;

namespace DesktopTurntable.Examples
{
    /// <summary>
    /// Microsoft Edge expansion plugin: hover an Edge window in the wheel space to get its open
    /// tabs and a 收藏夹 folder (bookmark tree, any depth, paged).
    /// Build: csc /target:library /codepage:65001 /out:dist\EdgeExpansion.dll
    ///            /reference:dist\DesktopTurntable.exe /reference:System.Web.Extensions.dll
    ///            examples\EdgeExpansion.cs examples\BrowserExpansionCommon.cs
    /// Install: copy dist\EdgeExpansion.dll to %LOCALAPPDATA%\DesktopTurntable\expansions.
    /// Remove the DLL to disable Edge support without touching Chrome.
    /// </summary>
    public sealed class EdgeExpansion : BrowserExpansionBase
    {
        public override string Id { get { return "edge-tabs-bookmarks"; } }

        public override string DisplayName { get { return "Edge · 标签页与收藏夹"; } }

        protected override string ProcessName { get { return "msedge.exe"; } }

        protected override string UserDataSubDir { get { return @"Microsoft\Edge\User Data"; } }
    }
}
