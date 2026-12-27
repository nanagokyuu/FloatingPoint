using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Colors are picked inside the menu: swatches and text weights.
// Stored as #AARRGGBB (the dot as #RRGGBB) in colors.txt.
partial class WinHelper
{
    static readonly string[] DotPalette = { "4285F4", "858585", "484848", "5B866E", "A77D48", "8A6C96", "393939" };
    static readonly string[] GlassPalette = { "FFFFFF", "ECECEC", "E0F0E8", "E7E0F4", "F4E9D8", "252525" };
    static readonly string[] TextPalette = { "242932", "FFFFFF", "555555", "2F7D5B", "8A3F6B", "868686" };
    static readonly SolidColorBrush SystemInk=new SolidColorBrush(Color.FromArgb(196,36,41,50));
    static readonly SolidColorBrush ChatInk=new SolidColorBrush(Color.FromArgb(196,36,41,50));
    static readonly FontWeight[] Weights={FontWeights.Normal,FontWeights.Medium,FontWeights.Bold};
    static int systemWeight=1;
    int chatWeight=0;
    static int LoadWeight(string value,int fallback){
        int index;return Int32.TryParse(value,out index)&&index>=0&&index<Weights.Length?index:fallback;
    }

    static string Rgb(string c) { return c.Substring(c.Length - 6); }
    static int Alpha(string c) { return c.Length == 9 ? Convert.ToInt32(c.Substring(1, 2), 16) : 255; }
    static string Compose(int a, string rgb) { return "#" + a.ToString("X2") + rgb; }
    // target: 0 dot, 1 chat background, 2 system, 3 conversation
    string GetColor(int t) { return t == 0 ? dotColor : t == 1 ? chatColor : t == 2 ? systemTextColor : chatTextColor; }
    void SetColor(int t, string v)
    {
        if (t == 0) dotColor = v; else if (t == 1) chatColor = v; else if (t == 2) systemTextColor = v; else chatTextColor = v;
        ApplyColors();
    }
    void PickSwatch(int t, string rgb)
    {
        SetColor(t, t == 0 ? "#" + rgb : Compose(Alpha(GetColor(t)), rgb));
        SaveColors(); AppearancePage();
    }
    Border Swatch(string rgb, bool selected, Action click)
    {
        var b = new Border {
            Width = 22, Height = 22, Margin = new Thickness(2), CornerRadius = new CornerRadius(7), Cursor = Cursors.Hand,
            Background = ColorOf("#" + rgb), BorderBrush = ColorOf(selected ? "#FF474747" : "#55686868"),
            BorderThickness = new Thickness(selected ? 2 : 1) };
        b.MouseLeftButtonDown += (o, e) => { e.Handled = true; b.CaptureMouse(); };
        b.MouseLeftButtonUp += (o, e) => { e.Handled = true; if (!b.IsMouseCaptured) return; b.ReleaseMouseCapture(); if (b.IsMouseOver) click(); };
        return b;
    }

    UIElement ColorRow(string title, string[] palette, int target)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var label = Label(title, 12, "#555555"); label.Width = 62; label.TextWrapping = TextWrapping.NoWrap;
        if(target==3){label.Foreground=ChatInk;label.FontWeight=Weights[chatWeight];}
        DockPanel.SetDock(label, Dock.Left); row.Children.Add(label);
        if(target>=2){
            int idx=target==2?systemWeight:chatWeight;
            var weight=Button("Aa",()=>{
                if(target==2)systemWeight=(systemWeight+1)%3;else chatWeight=(chatWeight+1)%3;
                ApplyColors();SaveColors();AppearancePage();
            });
            weight.Width=28;weight.Height=25;weight.Padding=new Thickness(0);
            var text=(TextBlock)weight.Child;text.FontWeight=Weights[idx];
            weight.ToolTip="字重 · "+new[]{"常规","中等","加粗"}[idx];
            DockPanel.SetDock(weight,Dock.Right);row.Children.Add(weight);
        }

        string now = Rgb(GetColor(target));
        var swatches = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var rgb in palette) {
            string pick = rgb;
            swatches.Children.Add(Swatch(pick, String.Equals(pick, now, StringComparison.OrdinalIgnoreCase), () => PickSwatch(target, pick)));
        }
        row.Children.Add(swatches);
        return row;
    }
}
