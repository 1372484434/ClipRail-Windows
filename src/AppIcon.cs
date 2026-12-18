using System;
using System.Drawing;
using System.Reflection;

namespace ClipRail
{
    internal static class AppIcon
    {
        public static Icon Tray(double scale)
        {
            int pixels = Math.Max(16, (int)Math.Round(16 * scale));
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ClipRail.ico"))
            using (var icon = new Icon(stream, pixels, pixels))
                return (Icon)icon.Clone();
        }
    }
}
