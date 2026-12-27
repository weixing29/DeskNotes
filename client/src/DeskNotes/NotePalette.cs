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
            new ColorInfo { Name = "Yellow", DisplayName = "奶油黄", Background = Color.FromArgb(250, 235, 176), Header = Color.FromArgb(239, 210, 118) },
            new ColorInfo { Name = "Mint", DisplayName = "薄荷绿", Background = Color.FromArgb(220, 236, 217), Header = Color.FromArgb(188, 217, 188) },
            new ColorInfo { Name = "Sky", DisplayName = "晴空蓝", Background = Color.FromArgb(224, 237, 246), Header = Color.FromArgb(189, 215, 232) },
            new ColorInfo { Name = "Lavender", DisplayName = "香芋紫", Background = Color.FromArgb(232, 224, 246), Header = Color.FromArgb(211, 197, 235) },
            new ColorInfo { Name = "Peach", DisplayName = "蜜桃橙", Background = Color.FromArgb(250, 228, 214), Header = Color.FromArgb(237, 200, 177) },
            new ColorInfo { Name = "Rose", DisplayName = "樱花粉", Background = Color.FromArgb(247, 225, 235), Header = Color.FromArgb(232, 194, 210) }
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
