using System.Text.RegularExpressions;
using Qud.UI;
using XRL.UI;
using static OccularMutation.SpokenText;
using static OccularMutation.Wording;

namespace OccularMutation
{
    // What an offer comes to, and what a thing costs.
    internal static class TradeSpeech
    {
        // The totals describe the offer being put together; nothing changes hands until it is offered.
        internal static string Totals(TradeScreen trade)
        {
            var totals = trade?.Totals;
            if (totals == null || totals.Length < 2) return null;
            string funds = _S("YouHave", Count("Drams", XRL.The.Player?.GetFreeDrams() ?? 0));
            if (totals[0] <= 0 && totals[1] <= 0) return Join(_S("NothingOffered"), funds);
            int net = TradeUI.CalculateTrade(totals[0], totals[1]);
            return Join(_S("Offer", TradeUI.FormatPrice(totals[0], TradeScreen.CostMultiple), TradeUI.FormatPrice(totals[1], TradeScreen.CostMultiple)),
                net > 0 ? _S("WouldPay", Count("Drams", net)) : net < 0 ? _S("WouldReceive", Count("Drams", -net)) : _S("EvenTrade"), funds);
        }

        // "[2.86]", before 2.0.213 "[$2.86]". Where nothing is paid the weight stands there, "[5 lbs.]".
        internal static string Price(string shown) => Regex.Replace(shown, @"\[\$?([\d.,]+)\]", found => _S("Drams", found.Groups[1]));
    }
}
