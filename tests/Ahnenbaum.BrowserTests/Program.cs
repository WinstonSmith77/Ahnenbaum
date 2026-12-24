using Ahnenbaum.BrowserTests;

// Starts the app with an empty database of its own, clicks through it in a headless Chrome and prints each check.
// Returns the number of failed checks. Build first (dotnet build): the app is started without building it.
return await BrowserTest.RunAsync();
