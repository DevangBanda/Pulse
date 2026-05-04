using Xunit;

namespace SignalBot.IntegrationTests;

/// <summary>
/// Serialises all WebApplicationFactory-based tests so they don't race on Program startup.
/// </summary>
[CollectionDefinition("WebApp")]
public sealed class WebAppTestCollection { }
