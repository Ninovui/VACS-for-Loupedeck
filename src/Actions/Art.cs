namespace Loupedeck.VacsPlugin.Actions;

using System.Globalization;
using System.Net;
using System.Text;

/// <summary>Draws the buttons: a background and an icon that tell the state, and at most two lines.</summary>
internal static class Art
{
    public const String Off = "#4a4f55";
    public const String On = "#0b7d36";
    public const String Phone = "#ffd000";
    public const String Alert = "#c01c28";
    public const String Ready = "#1a5599";
    public const String Dark = "#17191c";
    public const String Learning = "#7a2bbf";

    // Drawn on a 24 x 24 grid, {0} being the color of the text.
    public const String Headset = "<path d='M4 14v-2a8 8 0 0 1 16 0v2' fill='none'/><rect x='2.5' y='13' width='5' height='7.5' rx='2' fill='{0}'/><rect x='16.5' y='13' width='5' height='7.5' rx='2' fill='{0}'/><path d='M19 20.500c0 2-2 2.500-5 2.500' fill='none'/>";
    public const String HeadsetOff = "<path d='M4 14v-2a8 8 0 0 1 16 0v2' fill='none'/><rect x='2.5' y='13' width='5' height='7.5' rx='2' fill='none'/><rect x='16.5' y='13' width='5' height='7.5' rx='2' fill='none'/><path d='M3 2l18 20' fill='none'/>";
    public const String Handset = "<path d='M6.500 3l3 1 1.500 4.500-2 1.800a12 12 0 0 0 4.700 4.700l1.800-2 4.500 1.500 1 3c-.600 2-2.300 3-4 3A16 16 0 0 1 3.500 7c0-1.700 1-3.400 3-4z' fill='{0}'/>";
    public const String Ringing = Handset + "<path d='M14 2.500a7.500 7.500 0 0 1 7.500 7.500M14 6a4 4 0 0 1 4 4' fill='none'/>";
    public const String Talking = Handset + "<circle cx='15' cy='7' r='1.200' fill='{0}' stroke='none'/><circle cx='18.500' cy='7' r='1.200' fill='{0}' stroke='none'/><circle cx='22' cy='7' r='1.200' fill='{0}' stroke='none'/>";
    public const String HangUp = "<path d='M2 15c0-1.500 1-3 2.500-3.800 4.500-2.600 10.500-2.600 15 0C21 12 22 13.500 22 15l-.700 2.300-5-1-.500-3c-2.500-.800-5.100-.800-7.600 0l-.500 3-5 1z' fill='{0}'/>";
    public const String Replay = "<path d='M4 12a8.500 8.500 0 1 0 3-6.500' fill='none'/><path d='M8 1.500L6.500 6l4.700.800' fill='none'/><polygon points='10,8.500 16,12 10,15.500' fill='{0}'/>";
    public const String Stop = "<circle cx='12' cy='12' r='9.500' fill='none'/><rect x='8.500' y='8.500' width='7' height='7' fill='{0}'/>";
    public const String Empty = "<circle cx='12' cy='12' r='8.500' fill='none' stroke-dasharray='3 3.200'/><path d='M12 8.500v7M8.500 12h7' fill='none'/>";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static String Draw(String background, String icon, params String?[] lines) => Draw(background, icon, "", lines);

    /// <param name="badge">Small text in a corner.</param>
    public static String Draw(String background, String icon, String badge, String?[] lines)
    {
        var color = background == Phone ? "#000000" : background == Dark ? "#767b81" : "#ffffff";
        var texts = lines.Where(line => !String.IsNullOrEmpty(line)).Select(line => line!).ToList();
        var svg = new StringBuilder();
        svg.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 144 144'>");

        // The service takes a single color SVG for an icon and repaints it white.
        svg.Append("<rect width='0' height='0' fill='#010203'/><rect width='0' height='0' fill='#030201'/>");
        svg.Append(Invariant, $"<rect width='144' height='144' fill='{background}'/>");
        svg.Append("<rect width='144' height='5' fill='#ffffff' fill-opacity='0.18'/><rect y='139' width='144' height='5' fill='#000000' fill-opacity='0.25'/>");

        // Larger when there is nothing below.
        var scale = texts.Count == 0 ? 4.0 : texts.Count == 1 ? 3.1 : 2.5;
        var top = texts.Count == 0 ? 72 - (12 * scale) : 9;
        svg.Append(Invariant, $"<g transform='translate({72 - (12 * scale)} {top}) scale({scale})' stroke='{color}' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>")
            .Append(String.Format(Invariant, icon, color))
            .Append("</g>");

        for (var i = 0; i < texts.Count; i++)
        {
            Text(svg, texts[i], 72, 132 - ((texts.Count - 1 - i) * 31), 28, color);
        }

        if (badge.Length > 0)
        {
            Text(svg, badge, 118, 34, 24, color);
        }

        return svg.Append("</svg>").ToString();
    }

    /// <summary>Who is calling, above who is on the phone.</summary>
    public static String DrawWaiting(String background, String caller, String others, String party)
    {
        var color = background == Phone ? "#000000" : "#ffffff";
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 144 144'>");

        // The service takes a single color SVG for an icon and repaints it white.
        svg.Append("<rect width='0' height='0' fill='#010203'/><rect width='0' height='0' fill='#030201'/>");
        svg.Append(Invariant, $"<rect width='144' height='78' fill='{background}'/><rect y='78' width='144' height='66' fill='{Alert}'/><rect y='76' width='144' height='3' fill='#ffffff'/>");
        Small(svg, Ringing, 8, 6, color);
        Text(svg, $"LONG {others}".Trim(), 96, 30, 19, color);
        Text(svg, caller.Replace('_', ' '), 72, 66, 26, color);
        Small(svg, HangUp, 57, 82, "#ffffff");
        Text(svg, party.Replace('_', ' '), 72, 135, 24, "#ffffff");
        return svg.Append("</svg>").ToString();
    }

    /// <summary>The image of a description.</summary>
    public static BitmapImage Render(String svg, Int32 width, Int32 height)
    {
        using var builder = new BitmapBuilder(width, height);
        builder.Clear(BitmapColor.Black);
        using var image = BitmapImage.FromSvg(svg.Replace("<svg ", $"<svg width='{width}' height='{height}' ")) ?? throw new FormatException("Invalid SVG.");
        builder.DrawImage(image, 0, 0, width, height);
        return builder.ToImage();
    }

    /// <summary>LFML_MAC_APP on two lines: LFML, then MAC APP.</summary>
    public static String[] Split(String name) =>
        name.Split(['_', ' '], 2, StringSplitOptions.RemoveEmptyEntries).Select(part => part.Replace('_', ' ')).ToArray();

    private static void Small(StringBuilder svg, String icon, Int32 x, Int32 y, String color) => svg
        .Append(Invariant, $"<g transform='translate({x} {y}) scale(1.25)' stroke='{color}' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>")
        .Append(String.Format(Invariant, icon, color))
        .Append("</g>");

    private static void Text(StringBuilder svg, String text, Int32 x, Int32 y, Int32 size, String color)
    {
        // Verdana bold is about 0.75 times as wide as high.
        var fit = Math.Max(11, Math.Min(size, (Int32)(134 / (Math.Max(1, text.Length) * 0.75))));
        svg.Append(Invariant, $"<text x='{x}' y='{y}' font-family='Verdana' font-weight='bold' font-size='{fit}' text-anchor='middle' fill='{color}'>{WebUtility.HtmlEncode(text)}</text>");
    }
}
