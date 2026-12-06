// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.

using System.IO.Compression;
using System.Text;
using System.Xml;

using Xunit;

namespace MarkView.Avalonia.Svg.Tests;

/// <summary>
/// <see cref="SvgReferences.Contain"/>: an SVG keeps its own fragments and data images, and loses every reference
/// Svg.Skia would load from elsewhere. Builds no Avalonia object, so plain facts.
/// </summary>
public class SvgReferencesTests
{
    private const string Svg = "http://www.w3.org/2000/svg";

    private static string Contain(string svg) => Encoding.UTF8.GetString(SvgReferences.Contain(Encoding.UTF8.GetBytes(svg)));

    private static string Wrap(string content) =>
        $"<svg xmlns=\"{Svg}\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">{content}</svg>";

    [Theory]
    [InlineData("<image href=\"https://example.com/a.png\"/>", "<image />")]
    [InlineData("<image xlink:href=\"file:///etc/a.png\"/>", "<image />")]
    [InlineData("<image href=\"//server/share/a.png\"/>", "<image />")]
    [InlineData("<image href=\"a.png\"/>", "<image />")]
    [InlineData("<use href=\"https://example.com/b.svg#x\"/>", "<use />")]
    [InlineData("<feImage href=\"https://example.com/a.png\"/>", "<feImage />")]
    [InlineData("<use href=\"#x\"/>", "<use href=\"#x\" />")]
    [InlineData("<use xlink:href=\" #x\"/>", "<use xlink:href=\" #x\" />")]
    [InlineData("<image href=\"data:image/png;base64,AAAA\"/>", "<image href=\"data:image/png;base64,AAAA\" />")]
    [InlineData("<a href=\"https://example.com/\"><rect/></a>", "<a><rect /></a>")]
    public void References_outside_the_svg_are_removed(string content, string expected)
    {
        Assert.Equal(Wrap(expected), Contain(Wrap(content)));
    }

    [Fact]
    public void Other_attributes_named_href_in_another_namespace_stay()
    {
        var svg = $"<svg xmlns=\"{Svg}\" xmlns:x=\"urn:x\"><image x:href=\"https://example.com/a.png\"/></svg>";

        Assert.Equal(svg.Replace("\"/>", "\" />"), Contain(svg));
    }

    [Fact]
    public void An_svg_data_image_is_contained_in_turn()
    {
        var inner = Wrap("<image href=\"https://example.com/a.png\"/><use href=\"#y\"/>");
        var svg = Wrap($"<image href=\"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(inner))}\"/>");

        var href = Contain(svg).Split("href=\"")[1].Split('"')[0];

        Assert.StartsWith("data:image/svg+xml;base64,", href);
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(href["data:image/svg+xml;base64,".Length..]));
        Assert.Equal(Wrap("<image /><use href=\"#y\" />"), decoded);
    }

    [Fact]
    public void Svg_data_images_nested_too_deep_are_removed()
    {
        var svg = Wrap("<rect/>");
        for (var i = 0; i < 6; i++)
            svg = Wrap($"<image href=\"data:image/svg+xml,{Uri.EscapeDataString(svg)}\"/>");

        var result = Contain(svg);
        for (var i = 0; i < 4; i++)
            result = Encoding.UTF8.GetString(Convert.FromBase64String(result.Split("base64,")[1].Split('"')[0]));

        Assert.Equal(Wrap("<image />"), result);
    }

    [Fact]
    public void An_svg_data_image_that_is_not_xml_is_removed()
    {
        Assert.Equal(Wrap("<image />"), Contain(Wrap("<image href=\"data:image/svg+xml,not%20xml\"/>")));
    }

    [Fact]
    public void Stylesheet_instructions_and_the_document_type_are_removed_and_entities_expanded()
    {
        var svg = "<?xml version=\"1.0\"?><?xml-stylesheet type=\"text/css\" href=\"https://example.com/s.css\"?>"
            + $"<!DOCTYPE svg [<!ENTITY name \"value\">]><svg xmlns=\"{Svg}\"><text>&name;</text></svg>";

        Assert.Equal($"<svg xmlns=\"{Svg}\"><text>value</text></svg>", Contain(svg));
    }

    [Fact]
    public void External_entities_are_not_read()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "secret");
        try
        {
            var svg = $"<!DOCTYPE svg [<!ENTITY x SYSTEM \"{new Uri(path)}\">]><svg xmlns=\"{Svg}\"><text>&x;</text></svg>";

            Assert.DoesNotContain("secret", Contain(svg));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Entities_that_expand_too_far_are_refused()
    {
        var entities = "<!ENTITY a \"" + new string('a', 1000) + "\">";
        for (var i = 1; i < 5; i++)
            entities += $"<!ENTITY {(char)('a' + i)} \"{string.Concat(Enumerable.Repeat($"&{(char)('a' + i - 1)};", 100))}\">";
        var svg = $"<!DOCTYPE svg [{entities}]><svg xmlns=\"{Svg}\"><text>&e;</text></svg>";

        Assert.Throws<XmlException>(() => Contain(svg));
    }

    [Fact]
    public void A_gzipped_svg_is_read()
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest))
            gzip.Write(Encoding.UTF8.GetBytes(Wrap("<image href=\"https://example.com/a.png\"/>")));

        Assert.Equal(Wrap("<image />"), Encoding.UTF8.GetString(SvgReferences.Contain(compressed.ToArray())));
    }

    [Fact]
    public void Text_that_is_not_xml_throws()
    {
        Assert.Throws<XmlException>(() => SvgReferences.Contain(Encoding.UTF8.GetBytes("hello world")));
    }
}
