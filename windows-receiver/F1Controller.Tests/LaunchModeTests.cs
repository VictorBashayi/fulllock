using F1Controller.UI;

namespace F1Controller.Tests;

public class LaunchModeTests
{
    [Theory]
    [InlineData(1u)] // FILE_TYPE_DISK: > file
    [InlineData(3u)] // FILE_TYPE_PIPE: | pipe
    public void Pick_PipeAndFile_Headless(uint type) => Assert.Equal(Launch.Headless, LaunchMode.Pick(type));

    [Theory]
    [InlineData(0u)] // FILE_TYPE_UNKNOWN: no handle (double-click, Start menu)
    [InlineData(2u)] // FILE_TYPE_CHAR: a console
    public void Pick_NoHandleOrConsole_Window(uint type) => Assert.Equal(Launch.Window, LaunchMode.Pick(type));
}

public class SingleInstanceTests
{
    [Fact]
    public void SecondInstance_IsNotFirst()
    {
        var name = "FullLockTest-" + Guid.NewGuid().ToString("N");
        var first = new SingleInstance(name);
        using (var second = new SingleInstance(name))
        {
            Assert.True(first.IsFirst);
            Assert.False(second.IsFirst);
        }
        first.Dispose();
        using var third = new SingleInstance(name);
        Assert.True(third.IsFirst);
    }
}
