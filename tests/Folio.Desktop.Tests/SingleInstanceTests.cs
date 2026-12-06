using System.IO;
using Folio.Desktop.Services;

namespace Folio.Desktop.Tests;

public class SingleInstanceTests
{
    [Fact]
    public void Messages_RoundTrip_AndGarbageIsIgnored()
    {
        var paths = new[] { @"C:\Books\One.pdf", @"D:\Folder With Spaces\Two.pdf" };
        Assert.Equal(paths, SingleInstance.Decode(SingleInstance.Encode(paths)));
        Assert.Empty(SingleInstance.Decode(SingleInstance.Encode([])));
        Assert.Empty(SingleInstance.Decode("not json"));
        Assert.Empty(SingleInstance.Decode("""{"Kind":"delete","Paths":["C:\\x.pdf"]}"""));
        Assert.Empty(SingleInstance.Decode("""{"Kind":"open","Paths":null}"""));
    }

    [Fact]
    public void Names_AreStablePerLibrary_AndDifferBetweenLibraries()
    {
        Assert.Equal(SingleInstance.NameFor(@"C:\Lib"), SingleInstance.NameFor(@"c:\lib\"));
        Assert.NotEqual(SingleInstance.NameFor(@"C:\Lib"), SingleInstance.NameFor(@"C:\Lib2"));
    }

    [Fact]
    public async Task SecondLaunch_HandsItsFilesToTheFirst_AndCannotAcquire()
    {
        var name = SingleInstance.NameFor(Path.Combine(Path.GetTempPath(), "FolioSingle_" + Guid.NewGuid().ToString("N")));
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(name));

        var received = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        first!.Listen(paths => received.TrySetResult(paths));
        Assert.True(await SingleInstance.SendAsync(name, [@"C:\Books\Hand over.pdf"], TimeSpan.FromSeconds(5)));
        Assert.Equal([@"C:\Books\Hand over.pdf"], await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Sending_WhenNobodyListens_ReturnsFalse() =>
        Assert.False(await SingleInstance.SendAsync("Folio-nobody-" + Guid.NewGuid().ToString("N"), [], TimeSpan.FromMilliseconds(300)));
}
