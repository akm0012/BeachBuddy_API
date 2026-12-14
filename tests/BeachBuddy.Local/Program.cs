using BeachBuddy.Local;

if (!LocalApi.Accepts(args, Environment.GetEnvironmentVariables().Keys.Cast<string>()))
{
    Console.Error.WriteLine("Local API accepts no arguments, listener overrides or database settings.");
    return 2;
}

Directory.SetCurrentDirectory(AppContext.BaseDirectory);
try
{
    await using var api = await LocalApi.StartAsync();
    Console.WriteLine($"Beach Buddy local API at http://localhost:{LocalApi.Port} (synthetic data only)");
    Console.WriteLine("Use AppToken: local for legacy routes. Ctrl+C to stop and discard changes.");
    await api.WaitForShutdownAsync();
    return 0;
}
catch (IOException)
{
    Console.Error.WriteLine($"Cannot start the local API. Check that port {LocalApi.Port} is free.");
    return 1;
}
