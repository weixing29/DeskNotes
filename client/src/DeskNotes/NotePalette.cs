using System.Collections.Generic;
using System.Drawing;

namespace DeskNotes
{
    internal static class NotePalette
    {
        internal sealed class ColorInfo
        {
            public string Name { get; set; }
            public string DisplayName { get; set; }
            public Color Background { get; set; }
            public Color Header { get; set; }
        }

        internal static readonly List<ColorInfo> Colors = new List<ColorInfo>
        {
            new ColorInfo { Name = "Yellow", DisplayName = "奶油黄", Background = Color.FromArgb(255, 243, 181), Header = Color.FromArgb(247, 222, 126) },
            new ColorInfo { Name = "Mint", DisplayName = "薄荷绿", Background = Color.FromArgb(202, 240, 211), Header = Color.FromArgb(169, 224, 185) },
            new ColorInfo { Name = "Sky", DisplayName = "晴空蓝", Background = Color.FromArgb(202, 231, 252), Header = Color.FromArgb(164, 207, 241) },
            new ColorInfo { Name = "Lavender", DisplayName = "香芋紫", Background = Color.FromArgb(226, 214, 252), Header = Color.FromArgb(202, 183, 241) },
            new ColorInfo { Name = "Peach", DisplayName = "蜜桃橙", Background = Color.FromArgb(255, 218, 191), Header = Color.FromArgb(248, 195, 155) },
            new ColorInfo { Name = "Rose", DisplayName = "樱花粉", Background = Color.FromArgb(252, 210, 220), Header = Color.FromArgb(244, 180, 197) }
        };

        public static ColorInfo Find(string name)
        {
            foreach (ColorInfo color in Colors)
            {
                if (string.Equals(color.Name, name, System.StringComparison.OrdinalIgnoreCase))
                    return color;
            }
            return Colors[0];
        }
    }
}
