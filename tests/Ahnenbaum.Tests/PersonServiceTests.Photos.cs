using Ahnenbaum.Web.Data;
using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public sealed partial class PersonServiceTests
{
    [Fact]
    public void Keeps_the_dates_of_several_photos_of_a_person()
    {
        var cache = new PhotoDateCache();
        var time = DateTime.UtcNow;
        cache.Set(PhotoFiles.FileName(1, time), new DateOnly(1985, 7, 14));
        cache.Set(PhotoFiles.FileName(1, time.AddTicks(1)), null);
        Assert.True(cache.TryGet(PhotoFiles.FileName(1, time), out var first));
        Assert.Equal(new DateOnly(1985, 7, 14), first);
        Assert.True(cache.TryGet(PhotoFiles.FileName(1, time.AddTicks(1)), out _));
        Assert.False(cache.TryGet(PhotoFiles.FileName(2, time), out _));
    }

    [Fact]
    public async Task Stores_replaces_and_removes_a_photo()
    {
        var john = await Add("John");
        Assert.Empty(await service.GetPhotosAsync(john.Id));

        Assert.Null(await service.SetPhotoAsync(john.Id, TestJpeg.Small));
        Assert.Equal(TestJpeg.Small, (await service.GetMainPhotoAsync(john.Id))!.Data);
        var first = Assert.Single(await service.GetPhotosAsync(john.Id));

        byte[] other = [.. TestJpeg.Small, 0x00];
        Assert.Null(await service.SetPhotoAsync(john.Id, other));
        Assert.Equal(other, (await service.GetMainPhotoAsync(john.Id))!.Data);
        Assert.True(Assert.Single(await service.GetPhotosAsync(john.Id)).UpdatedAt >= first.UpdatedAt);

        Assert.Null(await service.SetPhotoAsync(john.Id, null));
        Assert.Null(await service.GetMainPhotoAsync(john.Id));
    }

    [Fact]
    public async Task Keeps_several_photos_in_their_order()
    {
        var john = await Add("John");
        byte[] a = [.. TestJpeg.Small, 1], b = [.. TestJpeg.Small, 2], c = [.. TestJpeg.Small, 3];
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, a), new(null, b), new(null, a)]));

        var saved = await service.GetPhotosAsync(john.Id);
        Assert.Equal(3, saved.Count);
        Assert.Equal(3, saved.Select(p => p.UpdatedAt).Distinct().Count());
        Assert.Equal([a, b, a], await Task.WhenAll(saved.Select(async p => (await service.GetPhotoAsync(p.Id))!.Data)));

        // The last one becomes the main photo, the first one is removed, a new one is added in between.
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(saved[2].Id, null), new(null, c), new(saved[1].Id, null)]));

        var now = await service.GetPhotosAsync(john.Id);
        Assert.Equal(saved[2].Id, now[0].Id);
        Assert.Equal(saved[1].Id, now[2].Id);
        Assert.Equal(c, (await service.GetPhotoAsync(now[1].Id))!.Data);
        Assert.Null(await service.GetPhotoAsync(saved[0].Id));
        Assert.Equal(saved[2].Id, (await service.GetPhotosOfAllAsync())[john.Id][0].Id);
    }

    [Fact]
    public async Task Keeps_the_entered_date_of_a_photo_and_removes_it_again()
    {
        var john = await Add("John");
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, TestJpeg.Small, "ABT 1987")]));
        var saved = Assert.Single(await service.GetPhotosAsync(john.Id));
        Assert.Equal("ABT 1987", saved.Date);
        var state = await service.GetPersonStateAsync(john.Id);

        Assert.Null(await service.SetPhotosAsync(john.Id, [new(saved.Id, null, "JUL 1987")]));
        Assert.Equal("JUL 1987", Assert.Single(await service.GetPhotosAsync(john.Id)).Date);
        Assert.NotEqual(state, await service.GetPersonStateAsync(john.Id));

        Assert.Null(await service.SetPhotosAsync(john.Id, [new(saved.Id, null)]));
        Assert.Null(Assert.Single(await service.GetPhotosAsync(john.Id)).Date);

        Assert.NotNull(await service.SetPhotosAsync(john.Id, [new(saved.Id, null, new string('1', Person.MaxDateLength + 1))]));
    }

    [Fact]
    public async Task Ignores_photos_of_someone_else()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        Assert.Null(await service.SetPhotoAsync(jane.Id, TestJpeg.Small));
        var janes = Assert.Single(await service.GetPhotosAsync(jane.Id));

        Assert.Null(await service.SetPhotosAsync(john.Id, [new(janes.Id, null)]));

        Assert.Empty(await service.GetPhotosAsync(john.Id));
        Assert.Single(await service.GetPhotosAsync(jane.Id));
    }

    [Fact]
    public async Task Refuses_photos_that_are_not_JPEG_or_too_large()
    {
        var john = await Add("John");

        Assert.Equal("Please choose a JPEG image.", await service.SetPhotoAsync(john.Id, "\x89PNG\r\n"u8.ToArray()));
        var large = new byte[PersonService.MaxPhotoBytes + 1];
        TestJpeg.Small.CopyTo(large, 0);
        Assert.Equal("The photo is too large (at most 20 MB).", await service.SetPhotoAsync(john.Id, large));
        Assert.Equal("The photo is too large (at most 20 MB).", await service.SetPhotosAsync(john.Id, [new(null, TestJpeg.Small), new(null, large)]));
        Assert.Equal("This person does not exist.", await service.SetPhotoAsync(999, TestJpeg.Small));
        Assert.Equal("This marriage or person does not exist.", await service.SetMarriagePhotosAsync(999, [new(null, TestJpeg.Small)]));
        Assert.Empty(await service.GetPhotosAsync(john.Id));
    }

    [Fact]
    public async Task Lists_the_photos_of_everyone_with_photos()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        Assert.Null(await service.SetPhotosAsync(jane.Id, [new(null, TestJpeg.Small), new(null, [.. TestJpeg.Small, 1])]));

        var all = await service.GetPhotosOfAllAsync();

        Assert.Equal([jane.Id], all.Keys);
        Assert.Equal(2, all[jane.Id].Count);
        Assert.Equal(await service.GetPhotosAsync(jane.Id), all[jane.Id]);
        Assert.False(all.ContainsKey(john.Id));
    }

    [Fact]
    public async Task Deleting_a_person_deletes_their_photos()
    {
        var john = await Add("John");
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, TestJpeg.Small), new(null, TestJpeg.Small)]));
        var ids = (await service.GetPhotosAsync(john.Id)).Select(p => p.Id).ToList();

        await service.DeleteAsync(john.Id);

        Assert.Empty(await service.GetPhotosAsync(john.Id));
        Assert.Null(await service.GetPhotoAsync(ids[0]));
    }

    [Fact]
    public async Task Knows_when_photos_were_taken()
    {
        var john = await Add("John");
        var jane = await Add("Jane");
        // Larger than the part that is read.
        byte[] dated = [.. TestJpeg.WithDates(true, (0x9003, "1985:07:14 12:30:00")), .. new byte[JpegMetadata.HeadBytes]];
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, dated), new(null, TestJpeg.Small)]));
        Assert.Null(await service.SetPhotoAsync(jane.Id, TestJpeg.Small));

        var date = new DateOnly(1985, 7, 14);
        Assert.Equal([date, null], (await service.GetPhotosAsync(john.Id)).Select(p => p.Created));
        Assert.Equal(date, (await service.GetPhotosOfAllAsync())[john.Id][0].Created);
        Assert.Null((await service.GetPhotosOfAllAsync())[jane.Id][0].Created);
    }

    [Fact]
    public async Task Finds_the_date_of_a_saved_photo_behind_other_large_segments()
    {
        var john = await Add("John");
        var jpeg = TestJpeg.WithDates(true, (0x9003, "1985:07:14 12:30:00"));
        byte[] segment = [0xFF, 0xE2, 0xFF, 0xFF, .. new byte[0xFFFF - 2]];
        byte[] photo = [.. jpeg[..2], .. segment, .. segment, .. jpeg[2..]];
        Assert.Null(await service.SetPhotoAsync(john.Id, photo));

        // The form reads the whole file, the family view only its beginning.
        Assert.Equal(new DateOnly(1985, 7, 14), JpegDate.Read(photo));
        Assert.Equal(new DateOnly(1985, 7, 14), Assert.Single(await service.GetPhotosAsync(john.Id)).Created);
    }

    [Fact]
    public async Task Reads_what_the_photo_files_say_about_themselves()
    {
        var john = await Add("John");
        var camera = TestJpeg.Create(true, (640, 480), new() { [0x0110] = "Made-up Cam" }, new() { [0x9003] = "1985:07:14 12:30:00" });
        Assert.Null(await service.SetPhotosAsync(john.Id, [new(null, camera), new(null, TestJpeg.Small)]));
        var photos = await service.GetPhotosAsync(john.Id);

        var details = await service.GetPhotoDetailsAsync(john.Id);

        Assert.Equal(camera.Length, details[photos[0].Id].Bytes);
        Assert.Equal(("Made-up Cam", 640, 480), (details[photos[0].Id].Metadata.Camera, details[photos[0].Id].Metadata.Width, details[photos[0].Id].Metadata.Height));
        Assert.False(details[photos[1].Id].Metadata.HasExif);
        Assert.Empty(await service.GetPhotoDetailsAsync(999));
    }

    [Fact]
    public async Task Reads_what_the_photo_files_of_a_marriage_say()
    {
        var (john, jane) = (await Add("John"), await Add("Jane"));
        Assert.Null(await service.SetSpousesAsync(john.Id, [jane.Id]));
        var marriage = Assert.Single(await service.GetAllMarriagesAsync()).Id;
        Assert.Null(await service.SetMarriagePhotosAsync(marriage, [new(null, TestJpeg.Create(true, (640, 480), []))]));

        var photo = Assert.Single(await service.GetMarriagePhotosAsync(marriage));

        Assert.Equal((640, 480), ((await service.GetMarriagePhotoDetailsAsync(marriage))[photo.Id].Metadata.Width, (await service.GetMarriagePhotoDetailsAsync(marriage))[photo.Id].Metadata.Height));
        Assert.True(photo.OfMarriage);
        Assert.StartsWith($"photos/marriage/{photo.Id}?v=", photo.Url, StringComparison.Ordinal);
        // One that cannot be made smaller is shown as it is.
        using var small = new SmallPhotos();
        Assert.Equal((await service.GetMarriagePhotoAsync(photo.Id))!.Data, (await new PersonService(factory, smallPhotos: small).GetMarriagePhotoAsync(photo.Id, small: true))!.Data);
    }

    [Fact]
    public async Task Reads_the_date_again_when_the_photo_is_replaced()
    {
        var john = await Add("John");
        Assert.Null(await service.SetPhotoAsync(john.Id, TestJpeg.WithDates(true, (0x9003, "1985:07:14 12:30:00"))));
        Assert.Equal(new DateOnly(1985, 7, 14), (await service.GetPhotosOfAllAsync())[john.Id][0].Created);

        Assert.Null(await service.SetPhotoAsync(john.Id, TestJpeg.WithDates(true, (0x9003, "1990:01:02 08:00:00"))));
        Assert.Equal(new DateOnly(1990, 1, 2), (await service.GetPhotosOfAllAsync())[john.Id][0].Created);

        Assert.Null(await service.SetPhotoAsync(john.Id, TestJpeg.Small));
        Assert.Null((await service.GetPhotosOfAllAsync())[john.Id][0].Created);
    }
}
