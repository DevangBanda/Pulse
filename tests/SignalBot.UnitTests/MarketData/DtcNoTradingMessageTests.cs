using System.IO;
using System.Linq;
using FluentAssertions;
using Xunit;

namespace SignalBot.UnitTests.MarketData;

public class DtcNoTradingMessageTests
{
    private static string MarketDataSourceDir()
    {
        // tests/SignalBot.UnitTests/bin/Debug/net8.0 -> repo root -> src/SignalBot.MarketData
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "SignalBot.MarketData")))
            dir = dir.Parent;
        dir.Should().NotBeNull("repo root with src/SignalBot.MarketData must be found");
        return Path.Combine(dir!.FullName, "src", "SignalBot.MarketData");
    }

    [Fact]
    public void MarketData_Source_ContainsNoOrderOrTradingDtcSymbols()
    {
        var banned = new[]
        {
            "SUBMIT_NEW_SINGLE_ORDER", "SubmitNewSingleOrder",
            "CANCEL_ORDER", "CancelOrder",
            "CANCEL_REPLACE_ORDER", "CancelReplaceOrder",
            "TRADE_ACCOUNTS_REQUEST", "OPEN_ORDERS_REQUEST",
            "ORDER_UPDATE", "POSITION_UPDATE",
            "SUBMIT_FLATTEN_POSITION", "FlattenPosition",
        };

        var files = Directory.EnumerateFiles(MarketDataSourceDir(), "*.cs", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var sym in banned)
                text.Should().NotContain(sym, $"{Path.GetFileName(file)} must contain no order/trading DTC symbol (ADR-0006)");
        }
    }
}
