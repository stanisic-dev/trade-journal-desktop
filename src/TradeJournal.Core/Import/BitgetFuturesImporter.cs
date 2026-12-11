using TradeJournal.Core.Domain;

namespace TradeJournal.Core.Import;

/// <summary>
/// Bitget futures "Order history" export: one row per order. Orders are rebuilt into round trips with
/// <see cref="PositionBuilder"/>; the P&amp;L is derived from the fills. Only the closing fee is in the file:
/// <c>NetProfits</c> is the realised P&amp;L minus that fee, so the fee is the gap between <c>Realized P/L</c>
/// and <c>NetProfits</c> on the closing row. The opening fee and funding are in no export of known layout,
/// so a trade's fees only cover the closing leg.
/// </summary>
public sealed class BitgetFuturesImporter : ImporterBase
{
    private static readonly string[] SymbolCol = ["Futures", "Symbol"];
    private static readonly string[] DirCol = ["Direction"];
    private static readonly string[] TimeCol = ["Date", "Time"];
    private static readonly string[] QtyCol = ["Executed", "Filled Quantity"];
    private static readonly string[] PriceCol = ["Average Price", "Price"];
    private static readonly string[] RealizedCol = ["Realized P/L", "Realized PnL"];
    private static readonly string[] NetCol = ["NetProfits", "Net Profit"];
    private static readonly string[] IdCol = ["Order ID", "Order Id"];

    public override string Id => "bitget-futures-csv";
    public override string DisplayName => "Bitget Futures — Order History";

    protected override IReadOnlyList<string[]> Required => [SymbolCol, DirCol, TimeCol, QtyCol, PriceCol, RealizedCol, NetCol];

    public override ImportOutcome Read(CsvTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        int time = table.Find(TimeCol), sym = table.Find(SymbolCol), dir = table.Find(DirCol), qty = table.Find(QtyCol),
            price = table.Find(PriceCol), realized = table.Find(RealizedCol), net = table.Find(NetCol), id = table.Find(IdCol);
        var fills = new List<Fill>();
        var issues = ForEachRow(table, row =>
        {
            var executed = Math.Abs(Values.Decimal(Cell(row, qty)) ?? 0m);
            if (executed == 0m)
            {
                // Unfilled or cancelled orders carry no fill.
                return;
            }

            var gross = Values.Decimal(Cell(row, realized));
            var netProfit = Values.Decimal(Cell(row, net));
            var fee = gross is null || netProfit is null ? 0m : Math.Max(0m, gross.Value - netProfit.Value);
            fills.Add(new Fill(
                Values.Date(Cell(row, time), "Date"),
                Cell(row, sym),
                ParseOrderDirection(Cell(row, dir)),
                executed,
                Values.RequiredDecimal(Cell(row, price), "Average Price"),
                fee,
                id >= 0 && Cell(row, id).Length > 0 ? Cell(row, id) : null));
        });

        var builder = new PositionBuilder(Id);
        var trades = new List<Trade>();
        foreach (var f in fills.OrderBy(f => f.Time))
        {
            trades.AddRange(builder.Add(f));
        }

        return new ImportOutcome(Id, trades, issues, builder.OpenSymbols.ToList());
    }
}
