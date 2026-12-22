using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Transfers;
using Microsoft.Extensions.Time.Testing;

namespace CopyFerry.Tests;

public class FileNameTests
{
    [Theory]
    [InlineData("photo.jpg", "photo.jpg")]
    [InlineData("a/b/c.txt", @"a\b\c.txt")]
    [InlineData("../../etc/passwd", @"etc\passwd")]
    [InlineData(@"C:\Windows\system.ini", @"C\Windows\system.ini")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("what?.txt", "what.txt")]
    [InlineData("trailing. ", "trailing")]
    [InlineData("", "file")]
    [InlineData("../..", "file")]
    [InlineData("ছবি/সমুদ্র.jpg", @"ছবি\সমুদ্র.jpg")] // Bangla names survive (SPEC section 19)
    public void Sanitize(string input, string expected) => Assert.Equal(expected, FileNames.SanitizeRelative(input));

    [Fact]
    public void Long_names_keep_their_extension()
    {
        var s = FileNames.SanitizeRelative(new string('a', 300) + ".pdf");
        Assert.Equal(120, s.Length);
        Assert.EndsWith(".pdf", s);
    }
}

public class ClipboardServiceTests
{
    readonly FakeTimeProvider _time = new();

    [Fact]
    public void Text_applied_from_the_phone_is_not_sent_back()
    {
        var c = new ClipboardService(_time);
        Assert.Equal("hello", c.OnRemote(new ClipboardData("hello", ClipboardService.Hash("hello"), "phone")));
        Assert.Null(c.OnLocalCopy("hello"));          // our own listener sees it: no echo
        Assert.NotNull(c.OnLocalCopy("something new"));
        Assert.Null(c.OnLocalCopy("something new"));  // same copy twice is sent once
        Assert.NotNull(c.OnLocalCopy("something new", manual: true));
    }

    [Fact]
    public void Pause_stops_both_directions_but_not_the_button()
    {
        var c = new ClipboardService(_time) { Paused = true };
        Assert.Null(c.OnLocalCopy("a"));
        Assert.Null(c.OnRemote(new ClipboardData("b", "", "phone")));
        Assert.NotNull(c.OnLocalCopy("a", manual: true));
    }

    [Fact]
    public void Over_1_MB_is_skipped_and_history_keeps_one_day()
    {
        var c = new ClipboardService(_time);
        Assert.Null(c.OnLocalCopy(new string('x', ClipboardService.MaxBytes + 1)));
        var sent = c.OnLocalCopy("keep")!;
        Assert.Equal(ClipboardService.Hash("keep"), sent.Hash);
        Assert.Single(c.Items);
        _time.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        Assert.Empty(c.Items);
    }
}
