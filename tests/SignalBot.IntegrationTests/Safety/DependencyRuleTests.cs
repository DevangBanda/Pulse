using System;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using Xunit;

namespace SignalBot.IntegrationTests.Safety;

/// <summary>
/// CI gate: enforces the no-execution-dependency boundary (09 §4.4, ADR-0006, 11 §1).
/// These tests verify at the assembly level — no broker or execution SDK may be referenced
/// by any SignalBot assembly, and Core must remain a pure leaf (no SignalBot dependencies).
/// </summary>
public sealed class DependencyRuleTests
{
    private static readonly string[] BannedAssemblyNameFragments =
    {
        // broker / execution SDK fragments — none may appear in any SignalBot assembly (ADR-0006, 11 §1)
        "Broker", "Execution", "OrderRouting", "Rithmic", "CQG", "Tradovate",
        "InteractiveBrokers", "IBApi", "TWS", "FIX", "QuickFix",
        "DTCProtocol", "DTCSharp", "NinjaTrader", "TradeStation",
        "Alpaca", "TD.Ameritrade", "AmericanFinancialExchange", "BrokerApi",
        "QuantData", "MBO", "L3Feed"
    };

    [Fact]
    public void Core_references_no_other_solution_assembly()
    {
        var core = Assembly.Load("SignalBot.Core");

        var referenced = core.GetReferencedAssemblies()
            .Select(a => a.Name ?? "")
            .Where(n => n.StartsWith("SignalBot.", StringComparison.Ordinal))
            .ToArray();

        referenced.Should().BeEmpty(
            "SignalBot.Core must not reference any other SignalBot assembly — " +
            "it is the pure root of the dependency graph (11 §1 dependency rule)");
    }

    [Theory]
    [InlineData("SignalBot.Core")]
    [InlineData("SignalBot.MarketData")]
    [InlineData("SignalBot.Levels")]
    [InlineData("SignalBot.Absorption")]
    [InlineData("SignalBot.Signals")]
    [InlineData("SignalBot.Journal")]
    [InlineData("SignalBot.Alerts")]
    [InlineData("SignalBot.App")]
    public void No_project_references_a_broker_or_execution_package(string assemblyName)
    {
        var asm = Assembly.Load(assemblyName);

        var referenced = asm.GetReferencedAssemblies()
            .Select(a => a.Name ?? "")
            .ToArray();

        foreach (var fragment in BannedAssemblyNameFragments)
            referenced.Should().NotContain(
                n => n.Contains(fragment, StringComparison.OrdinalIgnoreCase),
                $"{assemblyName} must not reference a broker/execution SDK matching '{fragment}' (ADR-0006)");
    }
}
