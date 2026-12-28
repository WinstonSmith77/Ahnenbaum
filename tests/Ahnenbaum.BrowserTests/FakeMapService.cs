using System.Net;
using System.Text;

namespace Ahnenbaum.BrowserTests;

/// <summary>Stands in for OpenStreetMap: knows the positions of two made-up places and gives an empty picture for every part of the map.</summary>
public sealed class FakeMapService : IDisposable
{
    private static readonly byte[] Tile = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private readonly HttpListener listener = new();

    public FakeMapService(Uri url)
    {
        Url = url;
        listener.Prefixes.Add(url.ToString());
        listener.Start();
        _ = AnswerAsync();
    }

    public Uri Url { get; }

    public void Dispose() => listener.Close();

    private async Task AnswerAsync()
    {
        try
        {
            while (true)
            {
                var context = await listener.GetContextAsync();
                var search = context.Request.Url!.AbsolutePath == "/search";
                var answer = !search ? Tile : Encoding.UTF8.GetBytes(context.Request.QueryString["q"] switch
                {
                    "Springfield" => """[{"lat":"39.8","lon":"-89.6"}]""",
                    "Ogdenville" => """[{"lat":"43.1","lon":"-85.2"}]""",
                    _ => "[]",
                });
                context.Response.ContentType = search ? "application/json" : "image/png";
                await context.Response.OutputStream.WriteAsync(answer);
                context.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // Stopped at the end of the test.
        }
    }
}
