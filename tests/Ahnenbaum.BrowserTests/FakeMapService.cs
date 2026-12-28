using System.Net;
using System.Text;

namespace Ahnenbaum.BrowserTests;

/// <summary>
/// Stands in for OpenStreetMap: knows the positions of a few made-up places and has the parts of the map that the pictures of the READMEs show
/// (Pictures/map, © OpenStreetMap contributors); every other part is an empty picture.
/// </summary>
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

    /// <summary>Where the part of the map with the path "/zoom/x/y.png" is kept, if it is.</summary>
    public static string TileFile(string path) => Path.Combine(AppContext.BaseDirectory, "Pictures", "map", path.Trim('/').Replace('/', '-'));

    private static async Task<byte[]> TileAsync(string path) => File.Exists(TileFile(path)) ? await File.ReadAllBytesAsync(TileFile(path)) : Tile;

    private async Task AnswerAsync()
    {
        try
        {
            while (true)
            {
                var context = await listener.GetContextAsync();
                var search = context.Request.Url!.AbsolutePath == "/search";
                var answer = !search ? await TileAsync(context.Request.Url.AbsolutePath) : Encoding.UTF8.GetBytes(context.Request.QueryString["q"] switch
                {
                    "Springfield" => """[{"lat":"39.8","lon":"-89.6"}]""",
                    "Ogdenville" => """[{"lat":"43.1","lon":"-85.2"}]""",
                    // The places of Pictures/family.json.
                    "Lindenhain" => """[{"lat":"51.55","lon":"12.50"}]""",
                    "Falkenau" => """[{"lat":"50.86","lon":"13.12"}]""",
                    "Rosenau" => """[{"lat":"50.90","lon":"11.60"}]""",
                    _ => "[]",
                });
                try
                {
                    context.Response.ContentType = search ? "application/json" : "image/png";
                    await context.Response.OutputStream.WriteAsync(answer);
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException or IOException)
                {
                    // The browser left the page before this part of the map arrived; the next request still needs an answer.
                }
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // Stopped at the end of the test.
        }
    }
}
