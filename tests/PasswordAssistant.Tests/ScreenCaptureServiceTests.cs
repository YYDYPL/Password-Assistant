using System.Windows;
using PasswordAssistant.App.Services;

namespace PasswordAssistant.Tests;

public sealed class ScreenCaptureServiceTests
{
    [Fact]
    public void ExtractImageBytes_ReadsBrowserPngStreamFormat()
    {
        var source = ImageUtilities.CreateSyntheticTestCredential();
        byte[]? result = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var data = new DataObject();
                data.SetData("PNG", new MemoryStream(source, writable: false));
                result = ScreenCaptureService.ExtractImageBytes(data);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.NotNull(result);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, result![..4]);
    }

    [Fact]
    public void ExtractImageBytes_ReadsHtmlDataImage()
    {
        var source = ImageUtilities.CreateSyntheticTestCredential();
        var data = new DataObject();
        data.SetData(DataFormats.Html, $"<img src=\"data:image/png;base64,{Convert.ToBase64String(source)}\">");

        var result = ScreenCaptureService.ExtractImageBytes(data);

        Assert.NotNull(result);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, result![..4]);
    }
}
