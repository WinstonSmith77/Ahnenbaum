using Ahnenbaum.BrowserTests;

// Starts the app several times, each with an empty database of its own, clicks through them at the same time in a headless Chrome and prints each check.
// Returns the number of failed checks. Build first (dotnet build): the app is started without building it.
// With part of the name of a group of checks (e.g. "map") only that one runs. With "pictures" it takes the pictures of the READMEs instead (docs/pictures).
TestApp.RemoveAbandoned();
var registrations = TestApp.CleanUpWhenInterrupted();
var result = args is ["pictures"] ? await ReadmePictures.TakeAsync() : await BrowserTest.RunAsync(args.FirstOrDefault());
foreach (var registration in registrations)
{
    registration.Dispose();
}

return result;
