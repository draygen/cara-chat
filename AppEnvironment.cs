using System;

namespace CaraChat;

/// <summary>Where this client points and how it was started.</summary>
public static class AppEnvironment
{
    /// <summary>
    /// Use 127.0.0.1, NOT "localhost": Windows resolves localhost to IPv6 ::1
    /// first and the WSL server binds IPv4, so "localhost" times out.
    /// </summary>
    public static string ApiUrl { get; } =
        Environment.GetEnvironmentVariable("CARA_API_URL")
        ?? Environment.GetEnvironmentVariable("AION_API_URL")
        ?? "http://127.0.0.1:8770";

    /// <summary>
    /// Set by the UI-automation harness. Suppresses the "start the WSL services
    /// if they are missing" behaviour so a test run can never touch the
    /// production ports.
    /// </summary>
    public static bool IsTestMode { get; } =
        string.Equals(Environment.GetEnvironmentVariable("CARA_TEST_MODE"), "1",
            StringComparison.Ordinal);
}
