using TradeJournal.Core.Domain;
using TradeJournal.Core.Import;

namespace TradeJournal.Core.Tests;

public class ImporterTests
{
    private readonly ImporterRegistry _registry = new();

    [Fact]
    public void Binance_fills_become_round_trips_including_a_flip()
    {
        var table = FixtureFiles.Load("binance-futures-trade-history.csv");
        Assert.IsType<BinanceFuturesImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);

        Assert.Equal(2, outcome.Trades.Count);
        var btc = outcome.Trades.Single(t => t.Symbol == "BTCUSDT");
        Assert.Equal(TradeSide.Long, btc.Side);
        Assert.Equal(59500m, btc.EntryPrice);
        Assert.Equal(30m, btc.GrossPnl);
        Assert.Equal(0.964m, btc.Fees);

        var eth = outcome.Trades.Single(t => t.Symbol == "ETHUSDT");
        Assert.Equal(TradeSide.Short, eth.Side);
        Assert.Equal(23m, eth.GrossPnl);
        Assert.Equal(1.3908m, eth.Fees);
        Assert.Equal(["ETHUSDT", "SOLUSDT"], outcome.StillOpen.Order());
        Assert.Empty(outcome.Issues);
    }

    [Fact]
    public void Binance_bnb_fees_are_flagged_not_guessed()
    {
        var table = CsvTable.Parse("Time,Symbol,Side,Price,Qty,Fee,Fee Asset,Realized Profit\n2026-07-01 00:00:00,BTCUSDT,BUY,100,1,0.001,BNB,0\n2026-07-01 01:00:00,BTCUSDT,SELL,101,1,0.001,BNB,1");
        var outcome = _registry.Read(table);
        Assert.Equal(0m, Assert.Single(outcome.Trades).Fees);
        Assert.Contains(outcome.Issues, i => i.Message.Contains("BNB", StringComparison.Ordinal));
    }

    [Fact]
    public void Bybit_closed_pnl_reads_rows_and_reports_the_bad_one()
    {
        var table = FixtureFiles.Load("bybit-closed-pnl.csv");
        Assert.IsType<BybitClosedPnlImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);
        Assert.Equal(2, outcome.Trades.Count);
        var issue = Assert.Single(outcome.Issues);
        Assert.Equal(4, issue.Row);

        var btc = outcome.Trades[0];
        Assert.Equal(TradeSide.Long, btc.Side);
        Assert.Equal(42.91m, btc.NetPnl);
        Assert.Equal("5f1e-0001", btc.ExternalId);
        Assert.Equal(TradeSide.Short, outcome.Trades[1].Side);
    }

    [Fact]
    public void Bybit_fee_columns_rebuild_the_gross()
    {
        var table = CsvTable.Parse("Contracts,Closing Direction,Qty,Entry Price,Exit Price,Closed P&L,Opening Fee,Closing Fee,Trade Time\nBTCUSDT,Sell,1,100,110,9.5,0.2,-0.3,2026-07-01 00:00:00");
        var t = Assert.Single(_registry.Read(table).Trades);
        Assert.Equal(10m, t.GrossPnl);
        Assert.Equal(0.5m, t.Fees);
        Assert.Equal(TradeSide.Long, t.Side);
    }

    [Fact]
    public void Okx_position_history_normalises_symbols_and_derives_gross_from_realized()
    {
        var table = FixtureFiles.Load("okx-position-history.csv");
        Assert.IsType<OkxPositionHistoryImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);
        Assert.Equal(2, outcome.Trades.Count);
        var btc = outcome.Trades[0];
        Assert.Equal("BTCUSDT", btc.Symbol);
        Assert.Equal(63500m, btc.EntryPrice);
        Assert.Equal(57.45m, btc.NetPnl);
        var eth = outcome.Trades[1];
        Assert.Equal(TradeSide.Short, eth.Side);
        Assert.Equal(-24m, eth.GrossPnl);
        Assert.Equal(-26.72m, eth.NetPnl);
    }

    [Fact]
    public void Mexc_order_history_becomes_round_trips_and_reads_the_zone_from_the_header()
    {
        var table = FixtureFiles.Load("mexc-futures-order-history.csv");
        Assert.IsType<MexcFuturesImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);

        Assert.Equal(2, outcome.Trades.Count);
        Assert.Empty(outcome.Issues);
        Assert.Empty(outcome.StillOpen);

        var btc = outcome.Trades.Single(t => t.Symbol == "BTCUSDT");
        Assert.Equal(TradeSide.Long, btc.Side);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 7, 40, 10, TimeSpan.Zero), btc.OpenedAt);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 20, 33, TimeSpan.Zero), btc.ClosedAt);
        Assert.Equal(165m, btc.GrossPnl);
        Assert.Equal(8.34m, btc.Fees);
        Assert.Equal(156.66m, btc.NetPnl);

        var eth = outcome.Trades.Single(t => t.Symbol == "ETHUSDT");
        Assert.Equal(TradeSide.Short, eth.Side);
        Assert.Equal(100m, eth.GrossPnl);
        Assert.Equal(5.42m, eth.Fees);
        Assert.Equal(94.58m, eth.NetPnl);
    }

    [Fact]
    public void Mexc_mx_fees_are_flagged_not_guessed()
    {
        var table = CsvTable.Parse("Time(UTC+08:00),Futures Trading Pair,Direction,Filled Qty (Crypto),Average Filled Price,Trading Fee,Fee-payment Crypto\n2026-07-08 15:40:10,BTCUSDT,open long,0.15,69000,0.5,MX\n2026-07-08 18:20:33,BTCUSDT,close long,0.15,70100,0.5,MX");
        var outcome = _registry.Read(table);
        Assert.Equal(0m, Assert.Single(outcome.Trades).Fees);
        Assert.Contains(outcome.Issues, i => i.Message.Contains("MX", StringComparison.Ordinal));
    }

    [Fact]
    public void Bitget_order_history_becomes_round_trips_with_closing_fees()
    {
        var table = FixtureFiles.Load("bitget-futures-order-history.csv");
        Assert.IsType<BitgetFuturesImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);

        Assert.Equal(2, outcome.Trades.Count);
        Assert.Empty(outcome.Issues);
        Assert.Empty(outcome.StillOpen);

        var btc = outcome.Trades.Single(t => t.Symbol == "BTCUSDT");
        Assert.Equal(TradeSide.Long, btc.Side);
        Assert.Equal(110m, btc.GrossPnl);
        Assert.Equal(0.84m, btc.Fees);
        Assert.Equal(109.16m, btc.NetPnl);

        var eth = outcome.Trades.Single(t => t.Symbol == "ETHUSDT");
        Assert.Equal(TradeSide.Short, eth.Side);
        Assert.Equal(100m, eth.GrossPnl);
        Assert.Equal(1.36m, eth.Fees);
        Assert.Equal(98.64m, eth.NetPnl);
    }

    [Fact]
    public void Exchange_formats_are_detected_before_the_generic_format()
    {
        var ids = _registry.Importers.Select(i => i.Id).ToList();
        Assert.True(ids.IndexOf("mexc-futures-csv") < ids.IndexOf("generic-csv"));
        Assert.True(ids.IndexOf("bitget-futures-csv") < ids.IndexOf("generic-csv"));
        Assert.IsType<MexcFuturesImporter>(_registry.Detect(FixtureFiles.Load("mexc-futures-order-history.csv")));
        Assert.IsType<BitgetFuturesImporter>(_registry.Detect(FixtureFiles.Load("bitget-futures-order-history.csv")));
    }

    [Fact]
    public void Generic_reads_risk_excursions_tags_and_notes()
    {
        var table = FixtureFiles.Load("generic.csv");
        Assert.IsType<GenericImporter>(_registry.Detect(table));
        var outcome = _registry.Read(table);
        Assert.Equal(2, outcome.Trades.Count);
        Assert.Contains("before", Assert.Single(outcome.Issues).Message, StringComparison.Ordinal);

        var aapl = outcome.Trades[0];
        Assert.Equal("g1", aapl.ExternalId);
        Assert.Equal(200m, aapl.GrossPnl);
        Assert.Equal(1.98m, aapl.RMultiple);
        Assert.Equal(260m, aapl.Mfe);
        Assert.Equal(["breakout", "a+ setup"], aapl.Tags.Select(t => t.Name));
        Assert.Equal("Clean break of the morning range, \"held\" well", aapl.Notes);

        var eur = outcome.Trades[1];
        Assert.Equal(TradeSide.Short, eur.Side);
        Assert.Equal(-20m, eur.GrossPnl);
        Assert.Equal(["fade", "fomo"], eur.Tags.Select(t => t.Name));
    }

    [Fact]
    public void Same_file_gives_same_external_ids()
    {
        var a = _registry.Read(FixtureFiles.Load("okx-position-history.csv"));
        var b = _registry.Read(FixtureFiles.Load("okx-position-history.csv"));
        Assert.Equal(a.Trades.Select(t => t.ExternalId), b.Trades.Select(t => t.ExternalId));
        Assert.All(a.Trades, t => Assert.Equal(24, t.ExternalId.Length));
    }

    [Fact]
    public void Unknown_file_is_refused_with_its_columns()
    {
        var ex = Assert.Throws<FormatException>(() => _registry.Read(CsvTable.Parse("foo,bar\n1,2")));
        Assert.Contains("foo, bar", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_can_be_forced()
    {
        var outcome = _registry.Read(FixtureFiles.Load("generic.csv"), "generic-csv");
        Assert.Equal("generic-csv", outcome.Format);
    }

    [Fact]
    public void Every_importer_has_a_unique_id() =>
        Assert.Equal(_registry.Importers.Count, _registry.Importers.Select(i => i.Id).Distinct().Count());
}
