using Sinkhole.MockPihole;

// dotnet run --project tests/Sinkhole.MockPihole [-- --https]
var https = args.Contains("--https");
await using var mock = await MockPihole.StartAsync("test-password", https, https ? 8444 : 8099);
Console.WriteLine($"Mock Pi-hole at {mock.Url}  password: test-password  (Ctrl+C to stop)");
await Task.Delay(Timeout.Infinite);
