using Xunit;

namespace Tavrn.Node.Tests.Web;

public sealed class WebFilesTests
{
    /// <summary>
    /// The folder with the web files once had the same name as the folder with the code of the web server, except
    /// for a capital letter. Windows treats both as one, so the build put source code next to the start page.
    /// </summary>
    [Fact]
    public void FolderWithWebFiles_ContainsNoSourceCode()
    {
        string programFolder = Path.GetDirectoryName(typeof(NodeHost).Assembly.Location)!;

        Assert.Empty(Directory.EnumerateFiles(programFolder, "*.cs", SearchOption.AllDirectories));
    }
}
