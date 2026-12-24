using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using DesktopTurntable;

internal static class PinCustomizationTests
{
    private static int _pass;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + name); }
        else { _fail++; Console.WriteLine("  FAIL " + name); }
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        string tempRoot = Path.Combine(Path.GetTempPath(), "DesktopTurntablePinCustomizationTests_" + Guid.NewGuid().ToString("N"));
        string oldSpace = SpacePins.OverrideFile;
        string oldIcons = CustomIcons.RootOverride;
        List<OpenWindowInfo> oldWindows = WheelSpaceBuilder.TestWindows;
        try
        {
            Directory.CreateDirectory(tempRoot);
            SpacePins.OverrideFile = Path.Combine(tempRoot, "space.txt");
            CustomIcons.RootOverride = Path.Combine(tempRoot, "icons");
            WheelSpaceBuilder.TestWindows = new List<OpenWindowInfo>();

            string error;
            string svg1 = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 64 64\"><rect width=\"64\" height=\"64\" rx=\"14\" fill=\"#22c55e\"/><path d=\"M18 32 L29 43 L47 21\" fill=\"none\" stroke=\"#fff\" stroke-width=\"7\"/></svg>";
            string svg2 = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 64 64\"><circle cx=\"32\" cy=\"32\" r=\"26\" fill=\"#f97316\"/></svg>";

            // --- reusable SVG library ---
            string id1 = CustomIconLibrary.ImportSvg(svg1, "绿色勾选.svg", out error);
            Check(!string.IsNullOrEmpty(id1) && CustomIconLibrary.IsValidId(id1), "valid SVG is stored and gets a content-addressed id");
            Check(File.Exists(CustomIconLibrary.FileForId(id1)), "library SVG file exists on disk");
            Check(CustomIconLibrary.ImportSvg(" " + svg1 + " ", "另一个名字", out error) == id1, "same markup is de-duplicated");
            List<CustomIconEntry> entries = CustomIconLibrary.ListEntries();
            Check(entries.Count == 1 && entries[0].Name == "绿色勾选" && entries[0].Id == id1, "library keeps the uploaded file name");
            Check(CustomIconLibrary.ImportSvg("not an svg", "bad", out error) == null && !string.IsNullOrEmpty(error), "invalid SVG is rejected with a user-facing error");
            Check(CustomIconLibrary.ImportSvg("", "empty", out error) == null, "empty SVG is rejected");
            Check(!CustomIconLibrary.IsValidId("../escape") && !CustomIconLibrary.IsValidId("abc"), "unsafe icon ids are rejected");
            using (Bitmap rendered = CustomIconLibrary.Render(id1, 64))
                Check(rendered != null && rendered.Width == 64 && rendered.Height == 64, "library icon renders at the requested size");

            // --- sidecar metadata on top of the existing plain space.txt ---
            string url = "https://example.com/";
            string github = "https://github.com/MoXiaobai1412/DesktopTurntable";
            SpacePins.Save(new List<string> { url, github });
            Check(File.ReadAllLines(SpacePins.DataFile).Length == 2, "space.txt remains the same plain two-line format");
            Check(SpacePinStore.Set(url, "  我的  入口\t", id1), "custom display name and icon id are saved");
            SpacePinProfile profile = SpacePinStore.Get("example.com");
            Check(profile.DisplayName == "我的 入口", "display name is trimmed and whitespace is normalized");
            Check(profile.IconId == id1, "profile keeps the selected library icon id");
            Check(SpacePinStore.EffectiveName("https://example.com") == "我的 入口", "effective name uses the custom label");
            Check(SpacePinStore.EffectiveName(github) == "github.com", "pins without metadata keep their default label");
            Check(File.ReadAllLines(SpacePins.DataFile)[0] == "https://example.com", "metadata never rewrites the pin list");
            Check(File.ReadAllText(SpacePinStore.MetadataFile, Encoding.UTF8).Contains(id1), "sidecar metadata contains the icon id on disk");

            // --- icon repository aggregation ---
            List<IconRepositoryItem> repo = IconRepository.ListItems();
            IconRepositoryItem libraryItem = null;
            for (int i = 0; i < repo.Count; i++) if (repo[i].Kind == "library" && repo[i].Id == id1) libraryItem = repo[i];
            Check(libraryItem != null, "uploaded icon appears in the custom icon repository");
            Check(libraryItem != null && libraryItem.UsedCount == 1 && libraryItem.Removable, "library icon reports usage and stays deletable from the gallery");
            Check(libraryItem != null && libraryItem.Name == "绿色勾选", "repository shows the friendly icon name");
            List<string> usingPins = IconRepository.PinsUsing(id1);
            Check(usingPins.Count == 1 && SpacePinStore.Get(usingPins[0]).IconId == id1, "reverse lookup reports which pin is bound to the icon");
            Check(IconRepository.IconfontUrl == "https://www.iconfont.cn/", "repository exposes the Alibaba iconfont link");
            string fakeDesktopFolder = Path.Combine(tempRoot, "桌面文件夹");
            Check(CustomIcons.SaveSvg(fakeDesktopFolder, svg2, out error), "legacy desktop icon SVG can be saved in the same icons root");
            repo = IconRepository.ListItems();
            IconRepositoryItem desktopItem = null;
            for (int i = 0; i < repo.Count; i++) if (repo[i].Kind == "desktop" && repo[i].SvgPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) desktopItem = repo[i];
            Check(desktopItem != null && repo.Count == 2, "repository also lists desktop custom icon SVGs");
            Check(desktopItem != null && desktopItem.Removable, "desktop custom icon card exposes bind and delete actions");
            string desktopLibraryId = IconRepository.EnsureLibraryIcon(desktopItem, out error);
            Check(CustomIconLibrary.IsValidId(desktopLibraryId) && File.Exists(CustomIconLibrary.FileForId(desktopLibraryId)) && desktopLibraryId != id1,
                "binding a desktop custom icon imports a reusable library copy");
            Check(IconRepository.EnsureLibraryIcon(desktopItem, out error) == desktopLibraryId,
                "importing the same desktop icon for binding is de-duplicated");
            Check(SpacePinStore.Set(github, "GitHub 仓库", desktopLibraryId), "imported desktop icon can be bound to a pin");
            Check(IconRepository.PinsUsing(desktopLibraryId).Contains(github) && SpacePinStore.Get(github).IconId == desktopLibraryId,
                "reverse lookup finds the pin bound to the imported desktop icon");
            string desktopSvgPath = Path.GetFullPath(desktopItem.SvgPath);
            string desktopIcoPath = Path.ChangeExtension(desktopSvgPath, ".ico");
            string desktopRestorePath = Path.ChangeExtension(desktopSvgPath, ".restore");
            File.WriteAllText(desktopIcoPath, "ico");
            File.WriteAllText(desktopRestorePath, "restore");
            Check(IconRepository.DeleteDesktopIcon(desktopItem, out error) && !File.Exists(desktopSvgPath) && !File.Exists(desktopIcoPath) && !File.Exists(desktopRestorePath),
                "deleting an orphan desktop icon removes its SVG, ico and restore files");
            Check(File.Exists(CustomIconLibrary.FileForId(desktopLibraryId)) && SpacePinStore.Get(github).IconId == desktopLibraryId && IconRepository.PinsUsing(desktopLibraryId).Contains(github),
                "deleting the desktop customization keeps the library copy and pin binding");
            string mappedFolder = Path.Combine(tempRoot, "映射到桌面的文件夹");
            Directory.CreateDirectory(mappedFolder);
            string mappedSvg = CustomIcons.GetSvgFile(mappedFolder);
            Check(CustomIcons.SaveSvg(mappedFolder, svg1, out error), "mapped desktop icon can be stored for delete test");
            IconRepositoryItem mappedItem = new IconRepositoryItem();
            mappedItem.Kind = "desktop";
            mappedItem.SourcePath = mappedFolder;
            mappedItem.SvgPath = mappedSvg;
            mappedItem.Removable = true;
            Check(IconRepository.DeleteDesktopIcon(mappedItem, out error) && !File.Exists(mappedSvg),
                "deleting a mapped desktop icon restores its source and removes the SVG");
            int importedUnbound;
            Check(CustomIconLibrary.RemoveAndUnbind(desktopLibraryId, out error, out importedUnbound) && importedUnbound == 1 &&
                SpacePinStore.Get(github).IconId == "" && SpacePinStore.Get(github).DisplayName == "GitHub 仓库" && !File.Exists(CustomIconLibrary.FileForId(desktopLibraryId)),
                "removing the imported library copy unbinds only its icon and preserves the display name");
            int unbound;
            Check(CustomIconLibrary.RemoveAndUnbind(id1, out error, out unbound) && !File.Exists(CustomIconLibrary.FileForId(id1)) && unbound == 1,
                "deleting a used library icon also removes the file and unbinds its pin");
            Check(SpacePinStore.Get(url).IconId == "" && SpacePinStore.Get(url).DisplayName == "我的 入口",
                "unbinding on delete clears the icon but preserves the custom display name");
            Check(IconRepository.PinsUsing(id1).Count == 0, "deleted library icon is no longer referenced by any pin");

            string unusedId = CustomIconLibrary.ImportSvg(svg2, "橙色圆形.svg", out error);
            Check(CustomIconLibrary.RemoveAndUnbind(unusedId, out error, out unbound) && unbound == 0 && !File.Exists(CustomIconLibrary.FileForId(unusedId)),
                "unused library icon can still be deleted directly");

            // --- wheel-space first ring uses the override ---
            Check(SpacePinStore.Set(url, "我的 入口", ""), "name-only customization is stored");
            SpacePinStore.Set(github, "GitHub 仓库", id1); // file was just removed: the builder must fall back safely
            WheelGeometry geometry = new WheelGeometry(1000, 700, 1f, 500f, 350f);
            int pinCount, windowCount;
            LoadedPage page = WheelSpaceBuilder.Build(geometry, out pinCount, out windowCount);
            try
            {
                Check(pinCount == 2 && windowCount == 0, "space builder keeps both customized pins");
                Check(page.Items[0].Name == "我的 入口", "first-ring item uses the custom display name");
                Check(page.Items[0].SpaceKind == WheelItem.KindSpaceUrl && page.Items[0].Icon != null, "custom-named URL still renders its default icon when no override exists");
                Check(page.Items[1].Name == "GitHub 仓库" && page.Items[1].Icon != null, "missing custom icon falls back to the default pin icon");
            }
            finally { page.Dispose(); }

            // valid icon override is actually rendered into the first ring
            string idGood = CustomIconLibrary.ImportSvg(svg1, "绿色勾选", out error);
            Check(idGood == id1, "re-importing the same SVG restores the same content-addressed id");
            Check(SpacePinStore.Set(github, "GitHub 仓库", idGood), "icon + name override is saved");
            LoadedPage page2 = WheelSpaceBuilder.Build(geometry, out pinCount, out windowCount);
            try
            {
                Check(page2.Items.Count == 2 && page2.Items[1].Icon != null, "space builder renders customized item with custom icon");
                Check(page2.Items[1].Name == "GitHub 仓库", "custom name still applies with custom icon");
                Check(page2.Items[1].Icon != null && page2.Items[1].Icon.Width > 0, "custom icon is a usable bitmap");
            }
            finally { page2.Dispose(); }

            // --- bind a repository SVG to real files (not just wheel-space pins) ---
            string targetRoot = Path.Combine(tempRoot, "targets");
            Directory.CreateDirectory(targetRoot);
            string fakeDesktop = Path.Combine(tempRoot, "fake-desktop");
            Directory.CreateDirectory(fakeDesktop);
            IconRepository.TestDesktopOverride = fakeDesktop;
            IconRepositoryItem bindItem = null;
            List<IconRepositoryItem> repoNow = IconRepository.ListItems();
            for (int i = 0; i < repoNow.Count; i++)
                if (repoNow[i].Kind == "library" && repoNow[i].Id == idGood) bindItem = repoNow[i];
            Check(bindItem != null, "gallery exposes the library icon used for arbitrary-file binding");

            string plainFile = Path.Combine(targetRoot, "季度报告.txt");
            File.WriteAllText(plainFile, "original file contents", Encoding.UTF8);
            string appliedPath;
            bool createdShortcut;
            string bindError;
            Check(IconRepository.CanApplyInPlace(targetRoot) && IconRepository.CanApplyInPlace(plainFile) == false,
                "directories can be customized in place while ordinary files need a shortcut");
            Check(!IconRepository.ApplyIconToTarget(bindItem, plainFile, false, out appliedPath, out createdShortcut, out bindError)
                && !string.IsNullOrEmpty(bindError) && File.ReadAllText(plainFile, Encoding.UTF8) == "original file contents",
                "ordinary file requires explicit shortcut consent and is never modified");
            Check(IconRepository.ApplyIconToTarget(bindItem, plainFile, true, out appliedPath, out createdShortcut, out bindError)
                && createdShortcut && appliedPath.StartsWith(fakeDesktop + Path.DirectorySeparatorChar) && File.Exists(appliedPath),
                "ordinary file gets a desktop shortcut bound to the chosen icon");
            Check(File.ReadAllText(plainFile, Encoding.UTF8) == "original file contents",
                "creating the bound shortcut leaves the original ordinary file untouched");
            string iconLocation;
            int iconIndex;
            Check(ShortcutResolver.TryGetIconLocation(appliedPath, out iconLocation, out iconIndex)
                && string.Equals(iconLocation, DesktopIconApplier.GetIcoFile(appliedPath), StringComparison.OrdinalIgnoreCase),
                "generated shortcut stores the rendered multi-resolution icon");
            Check(DesktopIconApplier.CanRestore(appliedPath) && DesktopIconApplier.Restore(appliedPath, out bindError),
                "generated shortcut icon can be restored");
            try { File.Delete(appliedPath); } catch { }

            string folderTarget = Path.Combine(targetRoot, "任意文件夹");
            Directory.CreateDirectory(folderTarget);
            Check(IconRepository.ApplyIconToTarget(bindItem, folderTarget, false, out appliedPath, out createdShortcut, out bindError)
                && !createdShortcut && appliedPath == folderTarget && DesktopIconApplier.CanRestore(folderTarget),
                "folder target is bound in place without creating a shortcut");
            Check(DesktopIconApplier.Restore(folderTarget, out bindError), "folder icon binding can be restored");

            string linkTarget = Path.Combine(targetRoot, "已有快捷方式.lnk");
            string linkError;
            Check(ShortcutResolver.CreateShortcut(linkTarget, plainFile, out linkError),
                "test shortcut to an ordinary file can be created");
            Check(IconRepository.ApplyIconToTarget(bindItem, linkTarget, false, out appliedPath, out createdShortcut, out bindError)
                && !createdShortcut && appliedPath == linkTarget
                && ShortcutResolver.TryGetIconLocation(linkTarget, out iconLocation, out iconIndex)
                && string.Equals(iconLocation, DesktopIconApplier.GetIcoFile(linkTarget), StringComparison.OrdinalIgnoreCase),
                "existing .lnk shortcut is bound in place and keeps pointing at its original target");
            Check(ShortcutResolver.ResolveLinkTarget(linkTarget) == plainFile, "binding an existing shortcut does not retarget it");
            Check(DesktopIconApplier.Restore(linkTarget, out bindError), "existing shortcut icon binding can be restored");
            try { File.Delete(linkTarget); } catch { }

            string urlTarget = Path.Combine(targetRoot, "示例网页.url");
            byte[] originalUrl = Encoding.UTF8.GetBytes("[InternetShortcut]\r\nURL=https://example.com/page?q=1\r\n");
            File.WriteAllBytes(urlTarget, originalUrl);
            Check(IconRepository.ApplyIconToTarget(bindItem, urlTarget, false, out appliedPath, out createdShortcut, out bindError)
                && !createdShortcut && appliedPath == urlTarget && File.ReadAllText(urlTarget, Encoding.UTF8).Contains("IconFile="),
                ".url internet shortcut is bound in place");
            Check(DesktopIconApplier.Restore(urlTarget, out bindError)
                && Convert.ToBase64String(File.ReadAllBytes(urlTarget)) == Convert.ToBase64String(originalUrl),
                ".url internet shortcut restores its original bytes exactly");
            IconRepository.TestDesktopOverride = null;

            // --- reset / cleanup ---
            Check(SpacePinStore.Set(url, "example.com", ""), "setting default name and empty icon clears the override");
            Check(SpacePinStore.Get(url).DisplayName == "" && SpacePinStore.Get(url).IconId == "", "cleared profile is empty");
            Check(SpacePinStore.Remove(github), "removing one pin removes its metadata entry");
            Check(SpacePinStore.Get(github).DisplayName == "" && !File.ReadAllText(SpacePinStore.MetadataFile, Encoding.UTF8).Contains("R2l0SHVi"), "other pin metadata survives and removed pin is gone");
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("  FAIL exception: " + ex);
        }
        finally
        {
            SpacePins.OverrideFile = oldSpace;
            CustomIcons.RootOverride = oldIcons;
            WheelSpaceBuilder.TestWindows = oldWindows;
            IconRepository.TestDesktopOverride = null;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
        Console.WriteLine("Passed: " + _pass + ", Failed: " + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
