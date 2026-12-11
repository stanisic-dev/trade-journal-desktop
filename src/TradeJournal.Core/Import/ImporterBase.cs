using TradeJournal.Core.Domain;

namespace TradeJournal.Core.Import;

/// <summary>Shared row loop: each row is read on its own and a bad row becomes an <see cref="ImportIssue"/>.</summary>
public abstract class ImporterBase : ITradeImporter
{
    public abstract string Id { get; }
    public abstract string DisplayName { get; }

    /// <summary>Column alias groups that must all be present.</summary>
    protected abstract IReadOnlyList<string[]> Required { get; }

    public virtual bool CanRead(CsvTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return Required.All(aliases => table.Has(aliases));
    }

    public abstract ImportOutcome Read(CsvTable table);

    protected static string Cell(IReadOnlyList<string> row, int index) => index >= 0 && index < row.Count ? row[index].Trim() : string.Empty;

    /// <summary>Runs <paramref name="readRow"/> on every row; exceptions from parsing become issues.</summary>
    protected static List<ImportIssue> ForEachRow(CsvTable table, Action<IReadOnlyList<string>> readRow)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(readRow);
        var issues = new List<ImportIssue>();
        for (var i = 0; i < table.Rows.Count; i++)
        {
            try
            {
                readRow(table.Rows[i]);
            }
            catch (FormatException ex)
            {
                issues.Add(new ImportIssue(i + 2, ex.Message));
            }
        }

        return issues;
    }

    protected static TradeSide ParseDirection(string raw)
    {
        var s = raw.Trim().ToUpperInvariant();
        if (s.Contains("LONG", StringComparison.Ordinal) || s is "BUY" or "B")
        {
            // "Close Long" closes a long; a plain BUY on a closed-trade export means a long.
            return TradeSide.Long;
        }

        if (s.Contains("SHORT", StringComparison.Ordinal) || s is "SELL" or "S")
        {
            return TradeSide.Short;
        }

        throw new FormatException(FormattableString.Invariant($"Unknown direction '{raw}'."));
    }

    /// <summary>
    /// Turns an order-history direction into a fill side. "open long" buys, "close long" and "sell long" sell;
    /// "open short" and "sell short" sell, "close short" and "buy short" buy.
    /// </summary>
    protected static FillSide ParseOrderDirection(string raw)
    {
        var s = raw.Trim().ToUpperInvariant();
        var opening = s.StartsWith("OPEN", StringComparison.Ordinal) || s is "BUY LONG" or "SELL SHORT";
        if (s.Contains("LONG", StringComparison.Ordinal))
        {
            return opening ? FillSide.Buy : FillSide.Sell;
        }

        if (s.Contains("SHORT", StringComparison.Ordinal))
        {
            return opening ? FillSide.Sell : FillSide.Buy;
        }

        return s switch
        {
            "BUY" or "B" => FillSide.Buy,
            "SELL" or "S" => FillSide.Sell,
            _ => throw new FormatException(FormattableString.Invariant($"Unknown direction '{raw}'.")),
        };
    }

    protected static Trade Finish(Trade trade, IReadOnlyList<string> row, string source)
    {
        trade.Source = source;
        trade.Symbol = trade.Symbol.ToUpperInvariant();
        if (string.IsNullOrEmpty(trade.ExternalId))
        {
            trade.ExternalId = PositionBuilder.StableId(source, trade.Symbol, trade.OpenedAt, row);
        }

        return trade;
    }
}
