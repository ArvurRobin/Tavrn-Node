using System.Text;
using Microsoft.Win32.SafeHandles;
using Tavrn.Node.Files;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Files;

public sealed class ContentInspectorTests : IDisposable
{
    private readonly TemporaryFolder _temporary = new();

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Theory]
    [InlineData("89504E470D0A1A0A0000000D4948445200000140000000F0", (int)MediaType.Png, 320, 240)]
    [InlineData("4749463839614001F000", (int)MediaType.Gif, 320, 240)]

    // JPEG: a preview comes first, then padding, and then the real frame.
    [InlineData("FFD8FFE000041122FFFFC2001108 00F0 0140 03", (int)MediaType.Jpeg, 320, 240)]

    // The three forms of WebP.
    [InlineData("52494646000000005745425056503858 0A000000 00000000 3F0100 EF0000", (int)MediaType.WebP, 320, 240)]
    [InlineData("5249464600000000574542505650384C 0A000000 2F 3FC13B00 0000000000", (int)MediaType.WebP, 320, 240)]
    [InlineData("52494646000000005745425056503820 0A000000 000000 9D012A 4001 F000", (int)MediaType.WebP, 320, 240)]

    [InlineData("52494646000000005741564566", (int)MediaType.Wav, 0, 0)]
    [InlineData("0000001C6674797069736F6D", (int)MediaType.Mp4, 0, 0)]
    [InlineData("0000001C667479704D344120", (int)MediaType.Mp4Audio, 0, 0)]
    [InlineData("1A45DFA39F42868101428284 7765626D", (int)MediaType.WebM, 0, 0)]
    [InlineData("4F67675300", (int)MediaType.Ogg, 0, 0)]
    [InlineData("664C614300", (int)MediaType.Flac, 0, 0)]
    [InlineData("49443304", (int)MediaType.Mp3, 0, 0)]
    [InlineData("FFFB9064", (int)MediaType.Mp3, 0, 0)]
    public void Inspect_RecognisesTheContent(string hex, int type, int width, int height)
    {
        Assert.Equal(new FileFacts((MediaType)type, width, height), Inspect(FromHex(hex)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("89")]
    [InlineData("89504E470D0A1A0A")]
    [InlineData("89504E470D0A1A0A0000000D4948445200000000000000F0")]
    [InlineData("89504E470D0A1A0A0000000D49484452FFFFFFFF000000F0")]
    [InlineData("474946383961")]
    [InlineData("FFD8FFE0")]
    [InlineData("FFD8FFE000041122FFDA0000000000000000")]
    [InlineData("524946460000000057454250")]
    [InlineData("1A45DFA39F428681014282886D6174726F736B61")]
    [InlineData("0000001C6674797068656963")]
    public void Inspect_WithADamagedOrUnknownFile_KnowsNothing(string hex)
    {
        Assert.Equal(default, Inspect(FromHex(hex)));
    }

    [Theory]
    [InlineData("<!DOCTYPE html><script>alert(1)</script>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script/></svg>")]
    [InlineData("MZ this could be a program")]
    public void Inspect_WithSomethingThatCouldRun_KnowsNothing(string text)
    {
        // So a browser always saves it, and never opens it on the address of the Node.
        Assert.Equal(default, Inspect(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void Inspect_WithAJpegOfEndlessParts_Ends()
    {
        byte[] file = new byte[1_000_000];
        for (int i = 0; i + 3 < file.Length; i += 4)
        {
            FromHex("FFE00002").CopyTo(file, i);
        }

        file[1] = 0xD8;
        file[2] = 0xFF;
        Assert.Equal(default, Inspect(file));
    }

    private static byte[] FromHex(string hex)
    {
        return Convert.FromHexString(hex.Replace(" ", "", StringComparison.Ordinal));
    }

    private FileFacts Inspect(byte[] content)
    {
        string path = _temporary.File("file");
        File.WriteAllBytes(path, content);
        using SafeFileHandle file = File.OpenHandle(path);
        return ContentInspector.Inspect(file);
    }
}
