using BeachBuddy.Local;
using BeachBuddy.Local.OpenApi;

if (args is ["--export-openapi"])
{
    var json = await V2Contract.GenerateAsync();
    const string file = "artifacts/beach-buddy-v2.json";
    Directory.CreateDirectory("artifacts");
    await File.WriteAllTextAsync(file, json);
    Console.WriteLine($"Validated {Path.GetFullPath(file)}");
    return 0;
}

var lookout = args is ["--lookout"] && Console.IsInputRedirected && Console.IsOutputRedirected;
if (!LocalApi.Accepts(lookout ? [] : args, Environment.GetEnvironmentVariables().Keys.Cast<string>()))
{
    Console.Error.WriteLine("Local API accepts no arguments, listener overrides or database settings.");
    return 2;
}

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
if (lookout)
{
    // Reserve stdout for the parent app. No application or provider logs belong on the pipe.
    var output = Console.Out;
    Console.SetOut(TextWriter.Null);
    return await LookoutBridge.RunAsync(Console.In, output);
}

try
{
    await using var api = await LocalApi.StartAsync();
    Console.WriteLine($"Beach Buddy local API at http://localhost:{LocalApi.Port} (synthetic data only)");
    Console.WriteLine($"Scalar API reference at http://localhost:{LocalApi.Port}/docs");
    Console.WriteLine("Use AppToken: local for legacy routes. Ctrl+C to stop and discard changes.");
    await api.WaitForShutdownAsync();
    return 0;
}
catch (IOException)
{
    Console.Error.WriteLine($"Cannot start the local API. Check that port {LocalApi.Port} is free.");
    return 1;
}
