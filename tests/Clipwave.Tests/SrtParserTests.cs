using Clipwave.Core.Editing.Captions;
using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class SrtParserTests
{
    [Fact]
    public void Parse_StandardFile_ReadsTimesAndText()
    {
        const string srt = """
            1
            00:00:01,000 --> 00:00:03,500
            Primeira linha

            2
            00:00:04,250 --> 00:00:06,000
            Segunda
            com duas linhas
            """;

        var segments = SrtParser.Parse(srt);

        Assert.Equal(2, segments.Count);
        Assert.Equal(1, segments[0].Start);
        Assert.Equal(3.5, segments[0].End);
        Assert.Equal("Primeira linha", segments[0].Text);
        Assert.Equal(4.25, segments[1].Start);
        Assert.Equal("Segunda\ncom duas linhas", segments[1].Text);
    }

    [Fact]
    public void Parse_ToleratesBomCrlfAndDotMilliseconds()
    {
        var srt = "\uFEFF1\r\n00:00:01.5 --> 00:00:02.250\r\nOlá, coração!\r\n";

        var segment = Assert.Single(SrtParser.Parse(srt));

        Assert.Equal(1.5, segment.Start);
        Assert.Equal(2.25, segment.End);
        Assert.Equal("Olá, coração!", segment.Text);
    }

    [Fact]
    public void Parse_SkipsBlocksWithoutTimesOrWithInvertedRange()
    {
        const string srt = """
            cabeçalho solto

            1
            00:00:05,000 --> 00:00:04,000
            invertida

            2
            00:00:01,000 --> 00:00:02,000
            válida
            """;

        var segment = Assert.Single(SrtParser.Parse(srt));

        Assert.Equal("válida", segment.Text);
    }

    [Fact]
    public void Write_UsesSubRipLayout()
    {
        var text = SrtParser.Write(new[]
        {
            new CaptionSegment { Start = 1, End = 2.5, Text = "uma" },
            new CaptionSegment { Start = 65.25, End = 67, Text = "duas\nlinhas" }
        }).Replace("\r\n", "\n");

        Assert.Contains("1\n00:00:01,000 --> 00:00:02,500\numa", text);
        Assert.Contains("2\n00:01:05,250 --> 00:01:07,000\nduas\nlinhas", text);
    }

    [Fact]
    public void WriteThenParse_RoundTrips()
    {
        var original = new[]
        {
            new CaptionSegment { Start = 0.5, End = 1.75, Text = "Acentuação: ação, coração — é possível!" },
            new CaptionSegment { Start = 2, End = 4.001, Text = "Segunda\ncom quebra" }
        };

        var parsed = SrtParser.Parse(SrtParser.Write(original));

        Assert.Equal(original.Length, parsed.Count);
        for (var i = 0; i < original.Length; i++)
        {
            Assert.Equal(original[i].Start, parsed[i].Start, 3);
            Assert.Equal(original[i].End, parsed[i].End, 3);
            Assert.Equal(original[i].Text, parsed[i].Text);
        }
    }

    [Theory]
    [InlineData(0, "00:00:00,000")]
    [InlineData(3725.5, "01:02:05,500")]
    [InlineData(59.9996, "00:01:00,000")]
    public void Timecode_FormatsSubRipTimestamps(double seconds, string expected) =>
        Assert.Equal(expected, SrtParser.Timecode(seconds));

    [Fact]
    public void ToTrack_BuildsReadyCaptionItems()
    {
        var track = SrtParser.ToTrack(new[]
        {
            new CaptionSegment { Start = 2, End = 3.5, Text = "olá" }
        });

        Assert.Equal(TrackKind.Captions, track.Kind);
        var item = Assert.Single(track.Items);
        Assert.Equal(2, item.TimelineStart);
        Assert.Equal(1.5, item.Duration);
        Assert.Equal(0, item.Caption!.Start);
        Assert.Equal(1.5, item.Caption.End);
        Assert.Equal("olá", item.Caption.Text);
    }
}
