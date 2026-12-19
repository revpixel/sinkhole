using Sinkhole.MockPihole;

// dotnet run --project tests/Sinkhole.MockPihole [-- --https]
var https = args.Contains("--https");
await using var mock = await MockPihole.StartAsync("test-password", https, https ? 8444 : 8099);
mock.AppPassword = "test-app-password";
mock.Restart = TimeSpan.FromSeconds(3);
mock.GravityStep = TimeSpan.FromMilliseconds(600);
Console.WriteLine($"Mock Pi-hole at {mock.Url}  passwords: test-password, test-app-password  (Ctrl+C to stop)");
await Task.Delay(Timeout.Infinite);
