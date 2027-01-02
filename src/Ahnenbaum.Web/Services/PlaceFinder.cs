using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Ahnenbaum.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Ahnenbaum.Web.Services;

/// <summary>
/// Knows where places are. A place is looked up once at OpenStreetMap (Nominatim), which gets only its name, and then kept in the database.
/// </summary>
public sealed class PlaceFinder(IDbContextFactory<FamilyTreeDbContext> dbFactory, HttpClient http, string? searchUrl = null, TimeSpan? pause = null) : IDisposable
{
    private const string DefaultSearchUrl = "https://nominatim.openstreetmap.org/search";

    // Nominatim allows one request per second: https://operations.osmfoundation.org/policies/nominatim/
    private readonly TimeSpan pause = pause ?? TimeSpan.FromSeconds(1.1);
    private readonly string searchUrl = searchUrl ?? DefaultSearchUrl;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task paused = Task.CompletedTask;

    public void Dispose() => gate.Dispose();

    /// <summary>All places looked up or set so far, by name.</summary>
    public async Task<Dictionary<string, PlacePosition>> GetAllAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.PlacePositions.AsNoTracking().ToDictionaryAsync(p => p.Name);
    }

    /// <summary>
    /// The position of the place, looked up if it is not known yet; without coordinates if there is no such place.
    /// Throws <see cref="HttpRequestException"/> if the service does not answer; then nothing is kept.
    /// </summary>
    public async Task<PlacePosition> FindAsync(string name, string language, CancellationToken stop = default)
    {
        await gate.WaitAsync(stop);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(stop);
            Task<PlacePosition?> KnownAsync() => db.PlacePositions.AsNoTracking().FirstOrDefaultAsync(p => p.Name == name, stop);
            if (await KnownAsync() is { } known)
            {
                return known;
            }

            var position = await LookUpAsync(name, language, stop);
            // The search takes a while: a backup restored in another tab meanwhile can have brought the place.
            if (await KnownAsync() is { } stored)
            {
                return stored;
            }

            db.PlacePositions.Add(position);
            try
            {
                await db.SaveChangesAsync(stop);
            }
            catch (Exception e) when (e is DbUpdateException or DbException)
            {
                // E.g. a full disk: the map can show the place all the same, and it is looked up again next time.
            }

            return position;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Puts a place where the user says it is.</summary>
    public async Task SetAsync(string name, double latitude, double longitude)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var position = await db.PlacePositions.FirstOrDefaultAsync(p => p.Name == name);
            if (position is null)
            {
                position = new PlacePosition { Name = name };
                db.PlacePositions.Add(position);
            }

            position.Latitude = latitude;
            position.Longitude = longitude;
            await db.SaveChangesAsync();
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<PlacePosition> LookUpAsync(string name, string language, CancellationToken stop)
    {
        await paused.WaitAsync(stop);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{searchUrl}?format=jsonv2&limit=1&q={Uri.EscapeDataString(name)}");
        request.Headers.UserAgent.ParseAdd("FamilyTreeMap/1.0");
        request.Headers.AcceptLanguage.ParseAdd(language);
        try
        {
            using var response = await http.SendAsync(request, stop);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
            var position = new PlacePosition { Name = name };
            if (json.RootElement.EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } first)
            {
                position.Latitude = Coordinate(first, "lat");
                position.Longitude = Coordinate(first, "lon");
            }

            return position;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException
            || (e is TaskCanceledException && !stop.IsCancellationRequested))
        {
            // E.g. the login page of a hotel network, or no answer in time.
            throw new HttpRequestException("The search for places gave no usable answer.", e);
        }
        finally
        {
            // The next request waits for this.
            paused = Task.Delay(pause, CancellationToken.None);
        }
    }

    // Sent as text: {"lat":"52.6058","lon":"11.8594"}.
    private static double Coordinate(JsonElement place, string name) => double.Parse(place.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);
}
