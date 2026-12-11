using System.Text.RegularExpressions;
using TradeJournal.Core.Domain;

namespace TradeJournal.Core.Import;

/// <summary>
/// MEXC futures "Order History" export: one row per order. Orders are rebuilt into round trips with
/// <see cref="PositionBuilder"/>; the exchange's own <c>Closing PNL</c> is not used, the P&amp;L is derived from
/// the fills. Fees paid in MX cannot be valued from the file and are counted as zero (reported as an issue once).
/// The display zone is written into the time column's name (<c>Time(UTC+08:00)</c>) and read from there; a plain
/// <c>Time</c> column is read as UTC.
/// </summary>
public sealed partial class MexcFuturesImporter : ImporterBase
{
    private static readonly string[] SymbolCol = ["Futures Trading Pair", "Pair"];
    private static readonly string[] DirCol = ["Direction"];
    private static readonly string[] QtyCol = ["Filled Qty (Crypto)", "Filled Qty"];
    private static readonly string[] PriceCol = ["Average Filled Price"];
    private static readonly string[] FeeCol = ["Trading Fee"];
    private static readonly string[] FeeAssetCol = ["Fee-payment Crypto", "Fee Currency"];
    private static readonly string[] IdCol = ["UID", "Order ID"];

    public override string Id => "mexc-futures-csv";
    public override string DisplayName => "MEXC Futures — Order History";

    protected override IReadOnlyList<string[]> Required => [SymbolCol, DirCol, QtyCol, PriceCol];

    public override bool CanRead(CsvTable table) => base.CanRead(table) && FindTimeColumn(table) >= 0;

    public override ImportOutcome Read(CsvTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        int time = FindTimeColumn(table);
        if (time < 0)
        {
            throw new FormatException("No Time column in this MEXC export.");
        }

        int sym = table.Find(SymbolCol), dir = table.Find(DirCol), qty = table.Find(QtyCol),
            price = table.Find(PriceCol), fee = table.Find(FeeCol), feeAsset = table.Find(FeeAssetCol), id = table.Find(IdCol);
        var offset = ReadZoneOffset(table.Headers[time]);
        var fills = new List<Fill>();
        var mxFees = false;
        var issues = ForEachRow(table, row =>
        {
            var filled = Math.Abs(Values.Decimal(Cell(row, qty)) ?? 0m);
            if (filled == 0m)
            {
                // Unfilled or cancelled orders carry no fill.
                return;
            }

            var asset = Cell(row, feeAsset);
            var feeText = Cell(row, fee);
            var feeValue = Math.Abs(Values.Decimal(feeText) ?? 0m);
            if (asset.Equals("MX", StringComparison.OrdinalIgnoreCase) || feeText.EndsWith("MX", StringComparison.OrdinalIgnoreCase))
            {
                mxFees = true;
                feeValue = 0m;
            }

            fills.Add(new Fill(
                ReadTime(Cell(row, time), offset),
                Cell(row, sym),
                ParseOrderDirection(Cell(row, dir)),
                filled,
                Values.RequiredDecimal(Cell(row, price), "Average Filled Price"),
                feeValue,
                id >= 0 && Cell(row, id).Length > 0 ? Cell(row, id) : null));
        });

        if (mxFees)
        {
            issues.Add(new ImportIssue(0, "Some fees were paid in MX; they are not included in net P&L."));
        }

        var builder = new PositionBuilder(Id);
        var trades = new List<Trade>();
        foreach (var f in fills.OrderBy(f => f.Time))
        {
            trades.AddRange(builder.Add(f));
        }

        return new ImportOutcome(Id, trades, issues, builder.OpenSymbols.ToList());
    }

    /// <summary>Index of the time column: the header is <c>Time</c> or <c>Time(UTC+hh:mm)</c>.</summary>
    private static int FindTimeColumn(CsvTable table)
    {
        for (var i = 0; i < table.Headers.Count; i++)
        {
            if (CsvTable.NormalizeHeader(table.Headers[i]).StartsWith("time", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Reads the <c>UTC+hh:mm</c> zone out of the time column's name, or null for a plain <c>Time</c>.</summary>
    private static TimeSpan? ReadZoneOffset(string header)
    {
        var m = ZonePattern().Match(header);
        if (!m.Success)
        {
            return null;
        }

        // TimeSpan.TryParse takes an optional minus but not a plus sign.
        var text = m.Groups[1].Value;
        var negative = text.StartsWith('-');
        if (!TimeSpan.TryParse(text.TrimStart('+', '-'), out var offset))
        {
            return null;
        }

        return negative ? -offset : offset;
    }

    private static DateTimeOffset ReadTime(string raw, TimeSpan? offset)
    {
        var parsed = Values.Date(raw, "Time");
        return offset is null ? parsed : new DateTimeOffset(parsed.DateTime, offset.Value);
    }

    [GeneratedRegex(@"UTC([+-]\d{2}:\d{2})")]
    private static partial Regex ZonePattern();
}
