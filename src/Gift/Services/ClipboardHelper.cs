using System;
using System.Collections.Specialized;
using System.IO;
using System.Windows;

namespace Gift.Services;

internal static class ClipboardHelper
{
    /// <summary>
    /// Puts the file on the clipboard the way Explorer's "Copy" does. Chat apps (WeChat, WeCom, DingTalk,
    /// Slack...), browsers and Explorer then receive the animated GIF itself; a bitmap format would only
    /// ever paste the first frame.
    /// </summary>
    public static void CopyFile(string path)
    {
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { path });
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1))); // DROPEFFECT_COPY
        Clipboard.SetDataObject(data, copy: true);
    }
}
