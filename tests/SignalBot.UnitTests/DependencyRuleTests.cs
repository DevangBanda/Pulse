using FluentAssertions;
using System.Reflection;
using Xunit;

namespace SignalBot.UnitTests;

/// <summary>
/// Verifies architectural dependency rules without requiring a dedicated ArchUnit library.
/// </summary>
public sealed class DependencyRuleTests
{
    private static Assembly CoreAssembly => typeof(SignalBot.Core.AssemblyMarker).Assembly;

    [Fact]
    public void Core_HasNoProjectReferences_ToOtherSignalBotAssemblies()
    {
        // Core must only reference the BCL, not any other SignalBot assembly.
        var coreRefs = CoreAssembly.GetReferencedAssemblies()
            .Select(r => r.Name ?? "")
            .Where(n => n.StartsWith("SignalBot.", StringComparison.Ordinal))
            .ToList();

        coreRefs.Should().BeEmpty(
            "SignalBot.Core must not reference any other SignalBot assembly — it is the root of the dependency graph");
    }

    [Fact]
    public void Core_DoesNotReference_BrokerOrExecutionPackages()
    {
        var forbidden = new[]
        {
            "DTCProtocol", "DTCSharp", "Interactive.Brokers", "NinjaTrader",
            "TradeStation", "Tradovate", "Alpaca", "TD.Ameritrade", "Rithmic",
            "CQG", "AmericanFinancialExchange", "OrderRouting", "BrokerApi"
        };

        var refs = CoreAssembly.GetReferencedAssemblies()
            .Select(r => r.Name ?? "")
            .ToList();

        foreach (var pkg in forbidden)
        {
            refs.Should().NotContain(r => r.Contains(pkg, StringComparison.OrdinalIgnoreCase),
                $"Core must not reference broker/execution package '{pkg}'");
        }
    }

    [Fact]
    public void Core_DoesNotReference_QuantDataPackages()
    {
        var forbidden = new[] { "QuantData", "MBO", "L3Feed", "OrderBook.L3" };

        var refs = CoreAssembly.GetReferencedAssemblies()
            .Select(r => r.Name ?? "")
            .ToList();

        foreach (var pkg in forbidden)
        {
            refs.Should().NotContain(r => r.Contains(pkg, StringComparison.OrdinalIgnoreCase),
                $"Core must not reference QuantData package '{pkg}' (excluded from V0 and V1)");
        }
    }

    [Fact]
    public void Core_DoesNotContainTypes_RelatedToOrderExecution()
    {
        var executionKeywords = new[]
        {
            "OrderPlacement", "OrderRouter", "OrderSubmit", "ExecutionAdapter",
            "BrokerAdapter", "TradeExecution", "AutoTrader", "PropFirm"
        };

        var typeNames = CoreAssembly.GetTypes().Select(t => t.Name).ToList();

        foreach (var keyword in executionKeywords)
        {
            typeNames.Should().NotContain(t => t.Contains(keyword, StringComparison.OrdinalIgnoreCase),
                $"Core must not contain type '{keyword}' — execution is explicitly excluded");
        }
    }

    [Fact]
    public void Journal_DoesNotReference_BrokerOrExecutionPackages()
    {
        var journalAsm = Assembly.Load("SignalBot.Journal");
        var forbidden = new[]
        {
            "DTCProtocol", "DTCSharp", "Interactive.Brokers", "NinjaTrader",
            "TradeStation", "Tradovate", "QuantData"
        };

        var refs = journalAsm.GetReferencedAssemblies()
            .Select(r => r.Name ?? "")
            .ToList();

        foreach (var pkg in forbidden)
        {
            refs.Should().NotContain(r => r.Contains(pkg, StringComparison.OrdinalIgnoreCase),
                $"Journal must not reference execution/broker package '{pkg}'");
        }
    }
}
