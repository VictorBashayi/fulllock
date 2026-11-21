using System.Windows.Media.Imaging;
using F1Controller.UI;

namespace F1Controller.Tests;

public class QrImageTests
{
    // WPF imaging wants an STA thread; xUnit runs tests on MTA pool threads
    static T OnSta<T>(Func<T> f)
    {
        T result = default!;
        Exception? error = null;
        var t = new Thread(() => { try { result = f(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
        return result;
    }

    [Fact]
    public void Render_IsSquare_AndFrozen()
    {
        var (w, h, frozen) = OnSta(() => { BitmapSource b = QrImage.Render("fulllock:K7QM2XPA9D"); return (b.PixelWidth, b.PixelHeight, b.IsFrozen); });
        Assert.True(w > 0);
        Assert.Equal(w, h);
        Assert.True(frozen);
    }

    [Fact]
    public void Render_SameText_SameSize() =>
        Assert.Equal(
            OnSta(() => QrImage.Render("fulllock:K7QM2XPA9D").PixelWidth),
            OnSta(() => QrImage.Render("fulllock:K7QM2XPA9D").PixelWidth));
}
